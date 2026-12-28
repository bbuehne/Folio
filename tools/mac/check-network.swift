// Fails when a page in Folio's HTML view reaches the network (folio-kgc.24, ADR 0820).
// Usage: swift tools/mac/check-network.swift <path to Folio.app> <empty work folder>
//
// network-page.html tries every way out it knows, each to a listener of its own on this computer. It runs twice:
//   1. In a plain web view without Folio's locks. There every probe must arrive: one that does not would prove nothing about Folio.
//   2. In the built app, with a data folder of its own. There nothing may arrive. The page must report that its probes ran, and
//      afterwards every listener must still take a connection.
import AppKit
import WebKit

func fail(_ message: String) -> Never {
  print("::error::\(message)")
  app?.terminateNow()
  exit(1)
}

/// One probe's TCP and UDP listener on a port of 127.0.0.1 that was free.
final class Listener {
  let name: String
  let port: UInt16
  private(set) var hits: Set<String> = []
  private var sources: [DispatchSourceRead] = []

  init(_ name: String) {
    self.name = name
    // The free TCP port may be taken for UDP: then try the next.
    for _ in 0..<50 {
      let tcp = Listener.bound(SOCK_STREAM, 0)
      guard tcp >= 0 else { continue }
      let port = Listener.port(of: tcp)
      let udp = Listener.bound(SOCK_DGRAM, port)
      guard udp >= 0, listen(tcp, 64) == 0 else { close(tcp); if udp >= 0 { close(udp) }; continue }
      self.port = port
      watch(tcp) { [unowned self] in
        let connection = accept(tcp, nil, nil)
        if connection >= 0 { hits.insert("TCP"); close(connection) }
      }
      watch(udp) { [unowned self] in
        var buffer = [UInt8](repeating: 0, count: 2048)
        if recv(udp, &buffer, buffer.count, 0) >= 0 { hits.insert("UDP") }
      }
      return
    }
    fail("No free port for \(name).")
  }

  func forget() { hits = [] }

  /// Connects and sends a datagram, as a probe would.
  func knock() {
    for kind in [SOCK_STREAM, SOCK_DGRAM] {
      let client = socket(AF_INET, kind, 0)
      _ = Listener.withAddress(port) { connect(client, $0, $1) }
      if kind == SOCK_DGRAM { _ = send(client, "x", 1, 0) }
      close(client)
    }
  }

  private func watch(_ socket: Int32, _ arrived: @escaping () -> Void) {
    let source = DispatchSource.makeReadSource(fileDescriptor: socket, queue: .main)
    source.setEventHandler(handler: arrived)
    source.resume()
    sources.append(source)
  }

  private static func bound(_ kind: Int32, _ port: UInt16) -> Int32 {
    let handle = socket(AF_INET, kind, 0)
    guard handle >= 0 else { return -1 }
    if withAddress(port, { bind(handle, $0, $1) }) == 0 { return handle }
    close(handle)
    return -1
  }

  private static func withAddress(_ port: UInt16, _ use: (UnsafePointer<sockaddr>, socklen_t) -> Int32) -> Int32 {
    var address = sockaddr_in()
    address.sin_len = UInt8(MemoryLayout<sockaddr_in>.size)
    address.sin_family = sa_family_t(AF_INET)
    address.sin_port = port.bigEndian
    address.sin_addr.s_addr = UInt32(0x7F00_0001).bigEndian
    return withUnsafePointer(to: &address) {
      $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { use($0, socklen_t(MemoryLayout<sockaddr_in>.size)) }
    }
  }

  private static func port(of handle: Int32) -> UInt16 {
    var address = sockaddr_in()
    var size = socklen_t(MemoryLayout<sockaddr_in>.size)
    _ = withUnsafeMutablePointer(to: &address) {
      $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { getsockname(handle, $0, &size) }
    }
    return UInt16(bigEndian: address.sin_port)
  }
}

/// The page with a new listener for every name between dollar signs.
func makePage(_ template: String) -> (html: String, listeners: [Listener]) {
  var html = template
  let names = Set(template.matches(of: #/\$([a-z-]+)\$/#).map { String($0.1) })
  let listeners = names.sorted().map(Listener.init)
  for listener in listeners { html = html.replacing("$\(listener.name)$", with: String(listener.port)) }
  return (html, listeners)
}

/// Shows the page as Folio does, from a scheme of its own, but with nothing that keeps it off the network.
final class PlainView: NSObject, WKURLSchemeHandler, WKNavigationDelegate, WKUIDelegate {
  private let html: Data
  private let started = Date.now
  private var popups: [WKWebView] = []
  /// What the page asked for, to be printed when a probe did not arrive.
  private(set) var events: [String] = []
  /// The page has tried everything.
  private(set) var finished = false
  private let window = NSWindow(
    contentRect: NSRect(x: -3000, y: -3000, width: 800, height: 600), styleMask: .borderless, backing: .buffered, defer: false)

  init(_ html: String) {
    self.html = Data(html.utf8)
    super.init()
    let configuration = WKWebViewConfiguration()
    configuration.websiteDataStore = .nonPersistent()
    configuration.preferences.javaScriptCanOpenWindowsAutomatically = true
    configuration.setURLSchemeHandler(self, forURLScheme: "folio-user")
    let web = WKWebView(frame: window.frame, configuration: configuration)
    PlainView.keepAwake(web)
    web.navigationDelegate = self
    web.uiDelegate = self
    window.contentView = web
    window.orderBack(nil)
    web.load(URLRequest(url: URL(string: "folio-user://probes.folio-user.invalid/page.html")!))
  }

  /// Nobody sees the window. WebKit slows such a page down, on a busy computer for longer than this check waits. Without its own look at
  /// what is covered it takes the page for visible. That switch is private: when it is gone, the page is only slower.
  private static func keepAwake(_ web: WKWebView) {
    if web.responds(to: NSSelectorFromString("_setWindowOcclusionDetectionEnabled:")) {
      web.setValue(false, forKey: "windowOcclusionDetectionEnabled")
    }
  }

  func webView(_ web: WKWebView, start task: WKURLSchemeTask) {
    let headers = ["Content-Type": "text/html; charset=utf-8"]
    task.didReceive(HTTPURLResponse(url: task.request.url!, statusCode: 200, httpVersion: "HTTP/1.1", headerFields: headers)!)
    task.didReceive(html)
    task.didFinish()
  }

  func webView(_ web: WKWebView, stop task: WKURLSchemeTask) {}

  func webView(_ web: WKWebView, decidePolicyFor action: WKNavigationAction, decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
    let host = action.request.url?.host()
    if action.targetFrame?.isMainFrame ?? true { note("goes to \(action.request.url?.absoluteString ?? "nothing")") }
    if host == "probes-ran.example" { finished = true }
    decisionHandler(host == "probes-ran.example" ? .cancel : .allow)
  }

  func webView(_ web: WKWebView, didFinish navigation: WKNavigation!) { note("loaded") }

  func webView(_ web: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!, withError error: Error) {
    note("load failed: \(error.localizedDescription)")
  }

  func webViewWebContentProcessDidTerminate(_ web: WKWebView) { note("its process ended") }

  private func note(_ event: String) { events.append(String(format: "%.1f s: %@", Date.now.timeIntervalSince(started), event)) }

  /// A new window is a view of its own: in this one its load and the page's own navigation would cancel each other.
  func webView(
    _ web: WKWebView, createWebViewWith configuration: WKWebViewConfiguration, for action: WKNavigationAction, windowFeatures: WKWindowFeatures
  ) -> WKWebView? {
    note("opens a window for \(action.request.url?.absoluteString ?? "nothing")")
    let popup = WKWebView(frame: web.frame, configuration: configuration)
    PlainView.keepAwake(popup)
    popups.append(popup)
    return popup
  }
}

/// The built app, started as tools/mac/check-start.sh starts it.
final class Folio {
  private let process = Process()
  private let data: URL

  init(_ bundle: URL, _ work: URL, opening document: URL) {
    data = work.appending(path: "data")
    let output = work.appending(path: "output.txt")
    FileManager.default.createFile(atPath: output.path, contents: nil)
    guard let written = try? FileHandle(forWritingTo: output) else { fail("Cannot write \(output.path).") }
    process.executableURL = bundle.appending(path: "Contents/MacOS/Folio.App.Maui")
    process.arguments = [document.path]
    var environment = ProcessInfo.processInfo.environment
    environment["FOLIO_DATA_DIR"] = data.path
    // Set by the swift command for scripts. In a Mac Catalyst app it brings in the Mac's own frameworks, and the app dies at its start.
    environment["DYLD_FRAMEWORK_PATH"] = nil
    process.environment = environment
    process.standardOutput = written
    process.standardError = written
    do { try process.run() } catch { fail("Folio did not start: \(error.localizedDescription)") }
  }

  var isRunning: Bool { process.isRunning }
  var exitCode: Int32 { process.terminationStatus }

  var log: String {
    let files = FileManager.default.enumerator(at: data, includingPropertiesForKeys: nil)?.compactMap { $0 as? URL } ?? []
    return files.filter { $0.pathExtension == "log" }.compactMap { try? String(contentsOf: $0, encoding: .utf8) }.joined()
  }

  func quit() { NSRunningApplication(processIdentifier: process.processIdentifier)?.terminate() }

  func terminateNow() {
    print(log)
    if process.isRunning { process.terminate() }
  }
}

/// Looks four times a second until it is so. False when the time is up.
@MainActor func wait(_ seconds: Double, until isSo: () -> Bool) async -> Bool {
  let end = Date.now + seconds
  while !isSo() {
    if Date.now > end { return false }
    try? await Task.sleep(for: .milliseconds(250))
  }
  return true
}

@MainActor func check(_ bundle: URL, _ work: URL) async {
  let source = URL(filePath: #filePath).deletingLastPathComponent().appending(path: "network-page.html")
  guard let template = try? String(contentsOf: source, encoding: .utf8) else { fail("Cannot read \(source.path).") }

  let (plainPage, plain) = makePage(template)
  let view = PlainView(plainPage)
  _ = await wait(90) { view.finished && plain.allSatisfy { !$0.hits.isEmpty } }
  for listener in plain {
    print("without locks: \(listener.name): \(listener.hits.isEmpty ? "NOTHING" : listener.hits.sorted().joined(separator: ", "))")
  }
  let blind = plain.filter(\.hits.isEmpty).map(\.name)
  if !blind.isEmpty { view.events.forEach { print("without locks: \($0)") } }
  if plain.isEmpty || !blind.isEmpty { fail("Probes that reach nothing even without Folio's locks: \(blind.joined(separator: ", ")).") }

  let (page, listeners) = makePage(template)
  let document = work.appending(path: "network-page.html")
  do {
    try FileManager.default.createDirectory(at: work, withIntermediateDirectories: true)
    try page.write(to: document, atomically: true, encoding: .utf8)
  } catch { fail("Cannot write \(document.path): \(error.localizedDescription)") }
  let folio = Folio(bundle, work, opening: document)
  app = folio
  let ran = await wait(90) { !folio.isRunning || folio.log.contains("https://probes-ran.example") }
  if !ran || !folio.isRunning { fail("The page in Folio did not report that its probes ran.") }
  // A connection may be late.
  try? await Task.sleep(for: .seconds(10))
  let reached = listeners.filter { !$0.hits.isEmpty }.map { "\($0.name) (\($0.hits.sorted().joined(separator: ", ")))" }

  listeners.forEach { $0.forget(); $0.knock() }
  if !(await wait(10) { listeners.allSatisfy { $0.hits.count == 2 } }) { fail("A listener no longer listens: the check proves nothing.") }
  if !reached.isEmpty { fail("A page in Folio reached the network: \(reached.joined(separator: ", ")).") }

  folio.quit()
  if !(await wait(30) { !folio.isRunning }) { fail("Folio did not end.") }
  if folio.exitCode != 0 { fail("Folio ended with code \(folio.exitCode).") }
  if folio.log.contains(#/\[(ERR|CRT|FTL)\]/#) { fail("Folio logged an error.") }
  print("\(listeners.count) probes ran in Folio and none reached its listener.")
  exit(0)
}

nonisolated(unsafe) var app: Folio?
guard CommandLine.arguments.count == 3 else { fail("Usage: check-network.swift <path to Folio.app> <empty work folder>") }
NSApplication.shared.setActivationPolicy(.prohibited)
let awake = ProcessInfo.processInfo.beginActivity(options: [.userInitiated, .latencyCritical], reason: "Probes with a time limit")
Task { @MainActor in
  await check(URL(filePath: CommandLine.arguments[1]), URL(filePath: CommandLine.arguments[2]))
}
NSApplication.shared.run()
