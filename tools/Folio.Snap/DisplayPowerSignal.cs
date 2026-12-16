using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Folio.Snap;

/// <summary>
/// Reads the console display state (<c>GUID_CONSOLE_DISPLAY_STATE</c>, 6FE69556-704A-47A0-8F24-C28D936FDA47: 0 off, 1 on, 2 dimmed;
/// Windows 8 and later) with <c>PowerSettingRegisterNotification</c> and a callback (powrprof.dll, no window or message loop needed).
/// Microsoft Learn: "Immediately after registration, the callback will be invoked with the current value of the power setting", so
/// one registration answers the question; it is then unregistered. Registering is read-only: it never changes a power setting or
/// wakes the display. Microsoft recommends this GUID over the older GUID_MONITOR_POWER_ON.
/// <para>Limit: it describes the physical console's display. In a remote desktop session or a virtual machine it may say off (or
/// on) regardless of whether the session draws, which is why <see cref="DisplayCheck"/> lets the render probe decide.</para>
/// </summary>
internal static unsafe partial class DisplayPowerSignal
{
    private static readonly Guid ConsoleDisplayState = new("6FE69556-704A-47A0-8F24-C28D936FDA47");

    private const uint DeviceNotifyCallback = 2;      // DEVICE_NOTIFY_CALLBACK (winuser.h)
    private const uint PbtPowerSettingChange = 0x8013; // PBT_POWERSETTINGCHANGE (winuser.h)

    /// <summary>Registers, waits up to <paramref name="timeout"/> for the first (current-value) callback, unregisters.</summary>
    public static DisplaySignalReading Read(TimeSpan timeout)
    {
        var state = new State();
        GCHandle context = GCHandle.Alloc(state);
        var parameters = (SubscribeParameters*)NativeMemory.Alloc((nuint)sizeof(SubscribeParameters));
        try
        {
            parameters->Callback = &OnSetting;
            parameters->Context = GCHandle.ToIntPtr(context);
            Guid guid = ConsoleDisplayState;
            uint error = PowerSettingRegisterNotification(&guid, DeviceNotifyCallback, (nint)parameters, out nint registration);
            if (error != 0)
            {
                return new DisplaySignalReading(DisplaySignal.Unknown, $"PowerSettingRegisterNotification failed with error {error}");
            }

            try
            {
                if (!state.Received.Wait(timeout))
                {
                    return new DisplaySignalReading(DisplaySignal.Unknown, $"no GUID_CONSOLE_DISPLAY_STATE notification within {timeout.TotalSeconds:0.#} s");
                }
            }
            finally
            {
                _ = PowerSettingUnregisterNotification(registration);
            }

            return FromValue(state.Value);
        }
        finally
        {
            NativeMemory.Free(parameters);
            // Unregistered above, so no further callback can use the context. The event is left to the collector rather than
            // disposed, so a callback already in flight at unregistration cannot hit a disposed object.
            context.Free();
        }
    }

    /// <summary>The documented MONITOR_DISPLAY_STATE values; anything else is Unknown.</summary>
    internal static DisplaySignalReading FromValue(uint value) => value switch
    {
        0 => new DisplaySignalReading(DisplaySignal.Off, "GUID_CONSOLE_DISPLAY_STATE = 0, PowerMonitorOff"),
        1 => new DisplaySignalReading(DisplaySignal.On, "GUID_CONSOLE_DISPLAY_STATE = 1, PowerMonitorOn"),
        2 => new DisplaySignalReading(DisplaySignal.Dimmed, "GUID_CONSOLE_DISPLAY_STATE = 2, PowerMonitorDim"),
        _ => new DisplaySignalReading(DisplaySignal.Unknown, $"GUID_CONSOLE_DISPLAY_STATE = {value}, not a documented value"),
    };

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint OnSetting(nint context, uint type, nint setting)
    {
        if (type != PbtPowerSettingChange || setting == 0)
        {
            return 0;
        }

        // POWERBROADCAST_SETTING: GUID PowerSetting (16 bytes), DWORD DataLength, UCHAR Data[DataLength].
        var payload = (byte*)setting;
        if (*(Guid*)payload != ConsoleDisplayState || *(uint*)(payload + 16) < 4)
        {
            return 0;
        }

        var state = (State)GCHandle.FromIntPtr(context).Target!;
        state.Value = *(uint*)(payload + 20);
        state.Received.Set();
        return 0;
    }

    private sealed class State
    {
        public ManualResetEventSlim Received { get; } = new(false);

        public uint Value { get; set; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SubscribeParameters
    {
        public delegate* unmanaged[Stdcall]<nint, uint, nint, uint> Callback;
        public nint Context;
    }

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSettingRegisterNotification(Guid* settingGuid, uint flags, nint recipient, out nint registrationHandle);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSettingUnregisterNotification(nint registrationHandle);
}
