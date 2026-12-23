namespace Folio.Core.SessionBridge;

/// <summary>
/// A message is valid but takes more than <see cref="SessionBridgeProtocol.MaxLineBytes"/> as one line. Text within the character
/// limit can: non-ASCII characters are written as escapes towards a session.
/// </summary>
public sealed class SessionMessageTooLongException(string message, string paramName) : ArgumentException(message, paramName);
