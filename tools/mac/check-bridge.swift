// Checks `Folio.App.Maui bridge` of a built Folio for Mac against a real Folio with a data folder of its own (ADR 0902): what it writes,
// how it ends, that it has no place in the Dock, and that a Folio it starts stays behind the window in use.
// Usage: swift check-bridge.swift <path to Folio.app> <empty work folder>
import AppKit
import Foundation

let app = URL(fileURLWithPath: CommandLine.arguments[1]).standardizedFileURL
let work = URL(fileURLWithPath: CommandLine.arguments[2]).standardizedFileURL
let program = app.appendingPathComponent("Contents/MacOS/Folio.App.Maui")
let data = work.appendingPathComponent("data dir")
let settings = data.appendingPathComponent("roaming/settings.json")
var folio: NSRunningApplication?
var checks = 0

func fail(_ text: String) -> Never {
    print("::error::\(text)")
    folio?.forceTerminate()
    exit(1)
}

func check(_ isTrue: Bool, _ text: String) {
    checks += 1
    if !isTrue { fail(text) }
    print("ok: \(text)")
}

/// One bridge. Its standard output is read as it comes, so nothing it writes is missed.
final class Bridge {
    let process = Process()
    private let input = Pipe(), output = Pipe(), errors = Pipe()
    private let lock = NSLock()
    private var written = Data()

    init(_ options: [String]) {
        process.executableURL = program
        process.arguments = ["bridge"] + options
        process.standardInput = input
        process.standardOutput = output
        process.standardError = errors
        output.fileHandleForReading.readabilityHandler = { [self] handle in
            let piece = handle.availableData
            lock.lock()
            written.append(piece)
            lock.unlock()
        }
        errors.fileHandleForReading.readabilityHandler = { _ = $0.availableData }
        do { try process.run() } catch { fail("The bridge did not start: \(error)") }
    }

    var text: String {
        lock.lock()
        defer { lock.unlock() }
        return String(decoding: written, as: UTF8.self)
    }

    /// The types and codes of what it wrote. Anything that is no protocol line ends the check.
    var said: [String] {
        text.split(separator: "\n").map { line in
            guard let object = try? JSONSerialization.jsonObject(with: Data(line.utf8)) as? [String: Any], let type = object["type"] as? String
            else { fail("Standard output has something else than protocol lines: \(line)") }
            return [type, object["code"] as? String].compactMap { $0 }.joined(separator: " ")
        }
    }

    func hello(_ session: String) {
        input.fileHandleForWriting.write(Data("{\"type\":\"hello\",\"session\":\"\(session)\",\"name\":\"check\",\"cwd\":\"/\",\"client\":\"check\",\"protocol\":3}\n".utf8))
    }

    func close() { try? input.fileHandleForWriting.close() }

    /// Its exit code, or nil when it still runs.
    func ended(within seconds: Double) -> Int32? {
        wait(seconds) { !self.process.isRunning } ? process.terminationStatus : nil
    }
}

func wait(_ seconds: Double, _ isDone: () -> Bool) -> Bool {
    let end = Date().addingTimeInterval(seconds)
    while !isDone() {
        if Date() > end { return false }
        RunLoop.current.run(until: Date().addingTimeInterval(0.05))
    }
    return true
}

func turnClaudeSessions(_ on: Bool) {
    do {
        try FileManager.default.createDirectory(at: settings.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data("{\"connections\":{\"claudeSessions\":\(on)}}".utf8).write(to: settings)
    } catch { fail("The settings could not be written: \(error)") }
}

func copies() -> [NSRunningApplication] {
    NSWorkspace.shared.runningApplications.filter { $0.bundleURL?.standardizedFileURL.path == app.path && !$0.isTerminated }
}

/// The new Folio, once it is in the list of programs.
func newFolio(besides old: Set<pid_t>) -> NSRunningApplication? {
    var found: NSRunningApplication?
    _ = wait(30) {
        found = copies().first { !old.contains($0.processIdentifier) }
        return found != nil
    }
    return found
}

let options = ["--data-dir", data.path]
turnClaudeSessions(true)

var bridge = Bridge(["--data-dir", "data"])
check(bridge.ended(within: 20) == 2 && bridge.text.isEmpty, "a data folder that is no full path: exit code 2, nothing on standard output")

bridge = Bridge(options)
bridge.close()
check(bridge.ended(within: 20) == 0 && bridge.text.isEmpty, "standard input closed before a hello: exit code 0, nothing on standard output")

bridge = Bridge(options + ["--no-start"])
bridge.hello("s-none")
check(bridge.ended(within: 20) == 3 && bridge.said == ["error folioUnavailable"], "no Folio and --no-start: folioUnavailable, exit code 3")

let before = Set(copies().map(\.processIdentifier))
let front = NSWorkspace.shared.frontmostApplication?.processIdentifier
bridge = Bridge(options)
bridge.hello("s-start")
folio = newFolio(besides: before)
check(folio != nil, "without a Folio the bridge starts one")
check(wait(40) { !bridge.said.isEmpty } && bridge.said == ["welcome"], "the session is welcomed")
_ = wait(3) { false } // its window comes a moment later
check(NSWorkspace.shared.frontmostApplication?.processIdentifier == front && folio!.isActive == false, "the program in front stays in front")
check(NSRunningApplication(processIdentifier: bridge.process.processIdentifier) == nil, "the bridge has no place in the Dock")

let second = Bridge(options + ["--no-start"])
second.hello("s-second")
check(wait(20) { !second.said.isEmpty } && second.said == ["welcome"], "a second session is welcomed beside it")
second.close()
check(second.ended(within: 20) == 0 && second.said == ["welcome"], "standard input closed: exit code 0, nothing more on standard output")
check(copies().filter { !before.contains($0.processIdentifier) }.count == 1, "one Folio runs, not two")

folio!.terminate()
check(bridge.ended(within: 40) == 3 && bridge.said == ["welcome", "error disconnected"], "Folio ends: disconnected, exit code 3")
check(wait(30) { folio!.isTerminated }, "Folio ends although a session was connected")

turnClaudeSessions(false)
bridge = Bridge(options)
bridge.hello("s-off")
folio = newFolio(besides: before)
check(wait(40) { !bridge.said.isEmpty } && bridge.said == ["waiting"], "the switch is off: the session waits for the person")
_ = wait(2) { false }
check(bridge.said == ["waiting"], "and is not welcomed by itself")
bridge.close()
check(bridge.ended(within: 20) == 0, "a session that gives up ends its bridge")
folio?.terminate()
check(folio != nil && wait(30) { folio!.isTerminated }, "Folio ends")
print("\(checks) checks passed.")
