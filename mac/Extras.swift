// Dayscape for macOS: settings, your own pictures, feedback and updates.
import SwiftUI
import AppKit
import CoreLocation
import ServiceManagement
import UniformTypeIdentifiers

// MARK: - languages
enum T {
    static let names = [("en", "English"), ("de", "Deutsch"), ("es", "Español"), ("fr", "Français"), ("pl", "Polski"), ("pt", "Português"), ("ru", "Русский"), ("sv", "Svenska")]
    static let order = ["de", "es", "fr", "pl", "pt", "ru", "sv"]                 // as in Strings.swift
    private static let table = (try? JSONSerialization.jsonObject(with: Data(TEXTS.utf8))) as? [String: [String]] ?? [:]
    private static var at: Int?
    static func set(_ l: String?) {
        let want = l.map { [$0] } ?? Locale.preferredLanguages.map { String($0.prefix(2)) }
        let hit = want.first { x in names.contains { $0.0 == x } } ?? "en"; at = order.firstIndex(of: hit)
    }
    static func r(_ k: String, _ a: String...) -> String {
        var s = at.flatMap { table[k]?[$0] } ?? k
        for x in a { if let r = s.range(of: "{}") { s.replaceSubrange(r, with: x) } }
        return s
    }
}

enum Sheet: Identifiable, Equatable { case settings, feedback, own([URL]); var id: String { switch self { case .settings: return "s"; case .feedback: return "f"; case .own: return "o" } } }

// MARK: - what the model does for all this
extension Model {
    func reload() { themes = Store.allThemes(); Pics.cache.removeAllObjects(); Light.forget() }
    /// The window's own look, whatever the rest of the Mac has.
    func look() { NSApplication.shared.appearance = config.style == "light" ? NSAppearance(named: .aqua) : config.style == "dark" ? NSAppearance(named: .darkAqua) : nil }

    // another landscape every day: the same one all day, the next one tomorrow
    func today(_ d: Int) {
        guard config.shuffle == true, !themes.isEmpty else { return }
        let ids = themes.map { $0.id }.sorted(); var d0 = d
        if ids[d % ids.count] == config.theme { d0 += 1 }
        var c = config; c.day = d; c.theme = ids[d0 % ids.count]; c.same = true; c.screens = [:]; c.held = nil
        let all = mons.sorted { a, b in (a.frame.origin == .zero ? 0 : 1, a.key) < (b.frame.origin == .zero ? 0 : 1, b.key) }.map { $0.key }     // the main one first
        if config.oneForAll != true, all.count > 1 {                    // each screen its own, as far apart in the list as they can be
            let step = max(1, ids.count / all.count); c.same = false
            for (i, k) in all.enumerated() { c.screens[k] = ids[(d0 + i * step) % ids.count] }
        }
        config = c; preview = Engine.themeID(c, screen)
    }
    /// For one screen (you right-clicked it), or for all of them (the switch in Settings).
    func showSun(_ on: Bool, on key: String? = nil) {
        var off: [String] = []
        if let k = key { off = mons.map { $0.key }.filter { $0 == k ? !on : !config.sun(on: $0) } }
        let none = key == nil ? !on : off.count == mons.count
        config.noSun = none ? true : nil; config.sunless = none || off.isEmpty ? nil : off; engine.update()
    }
    func showMoon(_ on: Bool, on key: String? = nil) {
        var off: [String] = []
        if let k = key { off = mons.map { $0.key }.filter { $0 == k ? !on : !config.moon(on: $0) } }
        let none = key == nil ? !on : off.count == mons.count          // hidden on every screen = switched off
        config.noMoon = none ? true : nil; config.moonless = none || off.isEmpty ? nil : off; engine.update()
    }
    func each(_ on: Bool) { config.oneForAll = on ? nil : true; shuffle(true) }
    func shuffle(_ on: Bool) { stopPlay(); config.day = nil; config.shuffle = on ? true : nil; engine.update(); if on { at = Model.nowSeconds() } }

    // an older setting turned the Mac dark at sunset. It is gone: the look you had comes back, once
    static var macIsDark: Bool { UserDefaults.standard.persistentDomain(forName: UserDefaults.globalDomain)?["AppleInterfaceStyle"] as? String == "Dark" }
    func lightAgain() { if config.dark == true { if let w = config.wasDark { Model.setDark(w) { _ in } }; config.dark = nil; config.wasDark = nil } }
    static func setDark(_ on: Bool, _ done: @escaping (Bool) -> Void) {
        if on == macIsDark { return done(true) }
        let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/bin/osascript")
        p.arguments = ["-e", "tell application \"System Events\" to tell appearance preferences to set dark mode to \(on)"]
        p.standardOutput = FileHandle.nullDevice; p.standardError = FileHandle.nullDevice
        p.terminationHandler = { q in DispatchQueue.main.async { done(q.terminationStatus == 0) } }
        do { try p.run() } catch { done(false) }
    }

    /// Day or Night in the menu: that picture stays until you choose Dynamic again.
    func hold(day: Bool) {
        if config.theme == nil { config.theme = themes.first?.id }
        let pic = { (id: String?) -> Held? in self.themes.first { $0.id == id }.map { Held(theme: $0.id, pic: day ? $0.noonAndNight.0 : $0.noonAndNight.1) } }
        guard pic(config.theme) != nil else { turn(true); return }
        config.held = config.same ? pic(config.theme).map { ["*": $0] } : Dictionary(uniqueKeysWithValues: Mon.now().compactMap { s in pic(Engine.themeID(config, s.key)).map { (s.key, $0) } })
        config.on = true; startWithMac(); engine.update(); lookThere(); changed()
    }

    // where you are
    func locate() {
        message = T.r("Looking…")
        Finder.shared.find { [weak self] l in
            guard let self = self else { return }
            guard let l = l else { self.message = T.r("Couldn't find you. Turn on Location Services in System Settings, or search for your city."); return }
            CLGeocoder().reverseGeocodeLocation(l) { hit, _ in
                self.config.place = Place(name: hit?.first?.locality ?? hit?.first?.name ?? String(format: "%.1f, %.1f", l.coordinate.latitude, l.coordinate.longitude), lat: l.coordinate.latitude, lon: l.coordinate.longitude)
                self.message = ""; self.picking = false; self.engine.update()
            }
        }
    }

    // your own pictures
    func askForPictures() {
        let p = NSOpenPanel(); p.allowsMultipleSelection = true; p.canChooseDirectories = true
        p.allowedContentTypes = [.image] + [UTType(filenameExtension: "ddw")].compactMap { $0 }
        p.message = T.r("A .heic from macOS, a .ddw theme, several photos of one place, or a single photo")
        if p.runModal() == .OK { add(p.urls) }
    }
    func dropped(_ ps: [NSItemProvider]) -> Bool {
        var us: [URL?] = Array(repeating: nil, count: ps.count); let g = DispatchGroup()
        for (i, p) in ps.enumerated() where p.canLoadObject(ofClass: URL.self) {
            g.enter(); _ = p.loadObject(ofClass: URL.self) { u, _ in DispatchQueue.main.async { us[i] = u; g.leave() } }
        }
        g.notify(queue: .main) { let all = us.compactMap { $0 }; if !all.isEmpty { self.add(all) } }
        return true
    }
    func add(_ us: [URL]) {
        guard adding == nil else { return }; message = ""
        var files: [URL] = []
        for u in us {
            if (try? u.resourceValues(forKeys: [.isDirectoryKey]))?.isDirectory == true { files += (try? FileManager.default.contentsOfDirectory(at: u, includingPropertiesForKeys: nil, options: .skipsHiddenFiles)) ?? [] } else { files.append(u) }
        }
        let ready = files.filter { $0.pathExtension.lowercased() == "ddw" || Own.schedule($0) != nil }
        let photos = files.filter { u in Own.types.contains(u.pathExtension.lowercased()) && !ready.contains(u) }
        if ready.isEmpty, photos.count > 1 { sheet = .own(Model.sorted(photos)); return }
        if ready.isEmpty, photos.isEmpty { message = T.r("Couldn't read the pictures"); return }
        bring(ready.isEmpty ? photos : ready) { u, step in
            if ready.isEmpty { return try Own.one(u, step) }
            let fp = Own.print(u); if Store.allThemes().contains(where: { $0.print == fp }) { throw Oops(T.r("You already have {}", u.deletingPathExtension().lastPathComponent)) }
            return u.pathExtension.lowercased() == "ddw" ? try Own.ddw(u, step) : try Own.heic(u, step)
        }
    }
    static func sorted(_ us: [URL]) -> [URL] {
        let t = us.map { Own.taken($0) }, w = us.map { Own.word($0) }
        if t.allSatisfy({ $0 != nil }), Set(t.map { $0! }).count == t.count { return zip(us, t).sorted { $0.1! < $1.1! }.map { $0.0 } }
        let byName = us.sorted { $0.lastPathComponent.localizedStandardCompare($1.lastPathComponent) == .orderedAscending }
        return w.contains(where: { $0 == nil }) ? byName : byName.enumerated().sorted { (Own.word($0.element)!, $0.offset) < (Own.word($1.element)!, $1.offset) }.map { $0.element }
    }
    func bring(_ us: [URL], _ make: @escaping (URL, @escaping (Double) -> Void) throws -> String) {
        adding = (us[0].deletingPathExtension().lastPathComponent, 0)
        DispatchQueue.global(qos: .userInitiated).async {
            var last: String?, bad: String?
            for (i, u) in us.enumerated() {
                do { last = try make(u) { f in DispatchQueue.main.async { self.adding = (u.deletingPathExtension().lastPathComponent, (Double(i) + f) / Double(us.count)) } } }
                catch { bad = error.localizedDescription }
            }
            DispatchQueue.main.async {
                self.adding = nil; self.reload(); if let b = bad { self.message = b }
                if let id = last { self.preview = id; self.use(id) }
            }
        }
    }

    // updates, inside the app
    func checkUpdate(_ force: Bool) {
        if updating != nil { return }; if force { asked = T.r("Looking…") }
        Updater.newest(force) { [weak self] v, ok in
            self?.fresh = v; if force { self?.asked = v != nil ? "" : ok ? T.r("You have the latest version") : T.r("No answer – check your internet") }
        }
    }
    func update() {
        guard let v = fresh, updating == nil else { return }
        updating = 0; message = ""; sheet = nil
        Updater.install(v, { [weak self] f in self?.updating = f }) { [weak self] err in
            if let e = err { self?.updating = nil; self?.message = e } else { NSApp.terminate(nil) }
        }
    }
}

final class Finder: NSObject, CLLocationManagerDelegate {
    static let shared = Finder()
    private let man = CLLocationManager(); private var done: ((CLLocation?) -> Void)?
    func find(_ d: @escaping (CLLocation?) -> Void) {
        done = d; man.delegate = self; man.desiredAccuracy = kCLLocationAccuracyKilometer
        if man.authorizationStatus == .notDetermined { man.requestWhenInUseAuthorization() } else { go() }
    }
    private func go() { if done == nil { return }; [.denied, .restricted].contains(man.authorizationStatus) ? end(nil) : man.requestLocation() }
    private func end(_ l: CLLocation?) { let d = done; done = nil; d?(l) }
    func locationManagerDidChangeAuthorization(_ m: CLLocationManager) { if m.authorizationStatus != .notDetermined { go() } }
    func locationManager(_ m: CLLocationManager, didUpdateLocations l: [CLLocation]) { end(l.last) }
    func locationManager(_ m: CLLocationManager, didFailWithError e: Error) { end(nil) }
}

// MARK: - updates from GitHub: asked at most every three hours
enum Updater {
    static let repo = "Dazfasta/dayscape", file = "Dayscape-macOS.zip"
    #if TEST
    static let from = ProcessInfo.processInfo.environment["DAYSCAPE_FROM"] ?? "https://github.com/\(repo)/releases/download"
    #else
    static let from = "https://github.com/\(repo)/releases/download"
    #endif
    static func newer(_ a: String, _ b: String) -> Bool { a.compare(b, options: .numeric) == .orderedDescending }
    static func newest(_ force: Bool, _ done: @escaping (String?, Bool) -> Void) {
        let u = UserDefaults.standard, now = Date().timeIntervalSince1970
        let known = { () -> String? in u.string(forKey: "latest").flatMap { newer($0, VERSION) ? $0 : nil } }
        if !force, now - u.double(forKey: "asked") < 3 * 3600 { return done(known(), true) }
        var r = URLRequest(url: URL(string: "https://api.github.com/repos/\(repo)/releases/latest")!, timeoutInterval: 8); r.setValue("Dayscape", forHTTPHeaderField: "User-Agent")
        URLSession.shared.dataTask(with: r) { d, _, _ in
            let j = d.flatMap { try? JSONSerialization.jsonObject(with: $0) as? [String: Any] }, tag = j?["tag_name"] as? String
            let mac = (j?["assets"] as? [[String: Any]] ?? []).contains { $0["name"] as? String == file }      // no version for the Mac in it: nothing to fetch
            DispatchQueue.main.async {
                if let t = tag { u.set(mac ? String(t.drop { $0 == "v" }) : "", forKey: "latest"); u.set(now, forKey: "asked") }
                done(known(), tag != nil)
            }
        }.resume()
    }
    private static var watch: NSKeyValueObservation?
    /// Fetches the new app, checks it, and lets a small helper swap the two once this one has quit.
    static func install(_ v: String, _ step: @escaping (Double) -> Void, _ done: @escaping (String?) -> Void) {
        let fm = FileManager.default, app = Bundle.main.bundleURL, end = { (e: String?) in DispatchQueue.main.async { watch = nil; done(e) } }
        guard app.pathExtension == "app", fm.isWritableFile(atPath: app.deletingLastPathComponent().path), fm.isWritableFile(atPath: app.path) else { return end(T.r("Move Dayscape to Applications, open it there and try again.")) }
        let task = URLSession.shared.downloadTask(with: URL(string: "\(from)/v\(v)/\(file)")!) { zip, resp, _ in
            let tmp = fm.temporaryDirectory.appendingPathComponent("dayscape-update-" + UUID().uuidString)
            let run = { (tool: String, args: [String]) -> Bool in let p = Process(); p.executableURL = URL(fileURLWithPath: tool); p.arguments = args; p.standardError = FileHandle.nullDevice; do { try p.run() } catch { return false }; p.waitUntilExit(); return p.terminationStatus == 0 }
            let fail = T.r("Update failed") + ". " + T.r("Nothing was changed. Try again later.")
            guard let zip = zip, (resp as? HTTPURLResponse)?.statusCode == 200, (try? fm.createDirectory(at: tmp, withIntermediateDirectories: true)) != nil,
                  run("/usr/bin/ditto", ["-x", "-k", zip.path, tmp.path]) else { try? fm.removeItem(at: tmp); return end(fail) }
            let neu = tmp.appendingPathComponent("Dayscape.app"), b = Bundle(url: neu)
            guard b?.bundleIdentifier == "io.github.dazfasta.Dayscape", b?.infoDictionary?["CFBundleShortVersionString"] as? String == v, run("/usr/bin/codesign", ["--verify", "--deep", neu.path]) else { try? fm.removeItem(at: tmp); return end(fail) }
            let q = { (s: String) in "'" + s.replacingOccurrences(of: "'", with: "'\\''") + "'" }, old = q(tmp.appendingPathComponent("old.app").path), here = q(app.path)
            let p = Process(); p.executableURL = URL(fileURLWithPath: "/bin/sh")
            p.arguments = ["-c", "while kill -0 \(ProcessInfo.processInfo.processIdentifier) 2>/dev/null; do sleep 0.2; done; if mv \(here) \(old); then mv \(q(neu.path)) \(here) || mv \(old) \(here); fi; open \(here); rm -rf \(q(tmp.path))"]
            do { try p.run(); end(nil) } catch { end(fail) }
        }
        watch = task.progress.observe(\.fractionCompleted) { p, _ in DispatchQueue.main.async { step(p.fractionCompleted) } }
        task.resume()
    }
}
struct UpdateBar: View {
    @ObservedObject var m: Model
    var body: some View {
        HStack(spacing: 14) {
            if let f = m.updating { Text(T.r("Updating Dayscape…")); ProgressView(value: f).frame(maxWidth: 260); Text("\(Int(f * 100)) %").monospacedDigit() }
            else { Text(T.r("Dayscape {} is available", m.fresh ?? "")).fontWeight(.semibold); Button(T.r("Update")) { m.update() }.buttonStyle(.borderedProminent).help(T.r("Downloads and installs the new version. Your themes and settings are kept.")) }
        }.font(.callout).frame(maxWidth: .infinity).padding(.vertical, 8).background(.bar)
    }
}

// MARK: - small parts of the window
struct Gear: View {
    @ObservedObject var m: Model
    var body: some View {
        Button { m.message = ""; m.sheet = .settings } label: { Image(systemName: "gearshape.fill").font(.callout).foregroundColor(.white).frame(width: 30, height: 30).background(.black.opacity(0.4), in: Circle()) }
            .buttonStyle(.plain).help(T.r("Your city, the moon, transitions, lock screen, language and more")).accessibilityLabel(T.r("Settings"))
    }
}
struct NewPictures: View {
    @ObservedObject var m: Model
    let l: Landscape
    var body: some View {
        Button { m.get(l) } label: { Label(m.themes.first { $0.id == l.id }?.starter == true ? T.r("Get the rest") : T.r("New pictures"), systemImage: "arrow.down.circle.fill").font(.callout.bold()).foregroundColor(.white).padding(.horizontal, 12).padding(.vertical, 6).background(.black.opacity(0.65), in: Capsule()) }
            .buttonStyle(.plain).help("8K · \(l.mb) MB\n" + T.r("Click to download"))
    }
}
struct AddCard: View {
    @ObservedObject var m: Model
    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            RoundedRectangle(cornerRadius: 12).strokeBorder(Color.primary.opacity(0.25), style: StrokeStyle(lineWidth: 1.5, dash: [6, 5])).background(Color.primary.opacity(0.04), in: RoundedRectangle(cornerRadius: 12))
                .aspectRatio(16 / 9, contentMode: .fit)
                .overlay {
                    if let a = m.adding { VStack(spacing: 8) { Text("\(Int(a.at * 100)) %").font(.title.bold()).monospacedDigit(); ProgressView(value: a.at).padding(.horizontal, 30) } }
                    else { Image(systemName: "plus").font(.system(size: 28, weight: .medium)).foregroundColor(.secondary) }
                }
            Text(m.adding?.name ?? " ").lineLimit(1)
        }
        .contentShape(Rectangle()).onTapGesture { if m.adding == nil { m.askForPictures() } }
        .help(T.r("A .heic from macOS, a .ddw theme, several photos of one place, or a single photo") + "\n" + T.r("You can also drop them on the window"))
        .accessibilityElement(children: .ignore).accessibilityLabel(T.r("Add Picture")).accessibilityAddTraits(.isButton)
    }
}

struct SheetView: View {
    @ObservedObject var m: Model
    let what: Sheet
    var body: some View {
        switch what {
        case .settings: Settings(m: m)
        case .feedback: Feedback(m: m)
        case .own(let us): OwnSheet(m: m, start: us.map { OwnPic(url: $0) })
        }
    }
}

// MARK: - settings
/// What a sheet remembers while it is open. (Not @State: that needs Xcode, and this builds without it.)
final class Note: ObservableObject {
    @Published var used = ""
    @Published var city = false
    @Published var text = ""
    @Published var who = ""
    @Published var state = 0                              // 1 sending, 2 sent, 3 didn't get through
    @Published var items: [OwnPic] = []
    @Published var name = ""
    @Published var times = false
    @Published var bad = false
}
struct Line<C: View>: View {                              // what it does stands under the name, in small
    let title: String, text: String, control: C
    init(_ t: String, _ s: String = "", @ViewBuilder _ c: () -> C) { title = t; text = s; control = c() }
    var body: some View {
        HStack(spacing: 14) {
            VStack(alignment: .leading, spacing: 2) { Text(title); if !text.isEmpty { Text(text).font(.caption).foregroundColor(.secondary).fixedSize(horizontal: false, vertical: true) } }
            Spacer(minLength: 8); control
        }
    }
}
struct Settings: View {
    @ObservedObject var m: Model
    @StateObject private var n = Note()
    private func flag(_ on: Bool, _ set: @escaping (Bool) -> Void) -> some View { Toggle("", isOn: Binding(get: { on }, set: set)).toggleStyle(.switch).labelsHidden() }
    private func choice<V: Hashable>(_ v: V, _ all: [(V, String)], _ set: @escaping (V) -> Void) -> some View {
        Picker("", selection: Binding(get: { v }, set: set)) { ForEach(all, id: \.0) { Text($0.1).tag($0.0) } }.labelsHidden().fixedSize()
    }
    var body: some View {
        let (rise, set) = Sun.times(Calendar.current.startOfDay(for: Date()), m.place.lat, m.place.lon)
        VStack(spacing: 0) {
            HStack { Text(T.r("Settings")).font(.title2.bold()); Spacer(); Button(T.r("Done")) { m.sheet = nil }.keyboardShortcut(.defaultAction) }.padding(.horizontal, 20).padding(.top, 18).padding(.bottom, 4)
            Form {
                Section {
                    Line(m.config.on ? T.r("Dayscape is on") : T.r("Dayscape is off"), m.config.on ? T.r("Your wallpaper follows the sun in {}", m.place.name) : T.r("Off puts your old wallpaper back")) { flag(m.config.on) { m.turn($0) } }
                    Line(m.place.name, rise != nil && set != nil ? T.r("Sunrise {} · Sunset {}", clock(rise!), clock(set!)) : T.r("Sunrise and sunset are worked out for this place")) {
                        Button(T.r("Change")) { m.message = ""; n.city = true }.popover(isPresented: $n.city) { PlacePicker(m: m) }.onChange(of: m.place) { _ in n.city = false }
                    }
                }
                Section(T.r("Wallpaper")) {
                    Line(T.r("Transitions"), T.r("How long one picture takes to fade into the next")) {
                        choice(m.config.fade ?? 3600, [(3600, T.r("Slow (1 hour)")), (1200, T.r("Medium (20 min)")), (0, T.r("Quick"))]) { m.config.fade = $0 == 3600 ? nil : $0; m.engine.update() }
                    }
                    Line(T.r("The sun"), T.r("Crosses the sky with the day, where the landscape has a travelling sun")) { flag(m.config.noSun != true) { m.showSun($0) } }
                    Line(T.r("The real moon"), T.r("In your landscape when it is up where you live, with tonight's shape")) { flag(m.config.noMoon != true) { m.showMoon($0) } }
                        .help(T.r("Bigger when it is close to the Earth, and red on nights with a total eclipse you can see.") + "\n" + T.r("Off: the landscapes are shown without a moon. Fjord and Winter Lake have northern lights instead."))
                    Line(T.r("New landscape every day"), T.r("Picks one of yours each morning")) { flag(m.config.shuffle == true) { m.shuffle($0) } }
                    if m.config.shuffle == true, m.mons.count > 1 { Line(T.r("Different on each screen"), T.r("Off: the same one on all screens")) { flag(m.config.oneForAll != true) { m.each($0) } } }
                    Line(T.r("Picture size"), T.r("Same as your screens is sharpest and lightest")) {
                        choice(m.config.size ?? 0, [(0, T.r("Same as my screens")), (1080, "1080p"), (1440, "1440p"), (2160, "4K"), (2880, "5K"), (-1, T.r("As big as they come"))]) { m.config.size = $0 == 0 ? nil : $0; m.engine.update() }
                    }
                    Line(T.r("Lock screen"), T.r("Follows your wallpaper automatically")) { Image(systemName: "checkmark").foregroundColor(.secondary) }
                }
                if m.mons.count > 1 {
                    Section(T.r("Leave a screen alone")) {
                        ForEach(m.mons) { s in Line(s.name) { flag((m.config.alone ?? []).contains(s.key)) { m.leaveAlone(s.key, $0) }.help(T.r("On: this screen keeps its own wallpaper. Off: it follows the sun.")) } }
                    }
                }
                Section("Mac") {
                    Line(T.r("Start at login"), T.r("So the wallpaper follows the sun after a restart too")) { flag(SMAppService.mainApp.status == .enabled) { m.atLogin($0) } }
                    Line(T.r("Icon in the menu bar"), T.r("Without it, open Dayscape from Applications")) { flag(m.config.hideIcon != true) { m.config.hideIcon = $0 ? nil : true; m.changed() } }
                }
                Section(T.r("Appearance")) {
                    Line(T.r("Dark mode"), T.r("How this window looks. Follow the device: dark when the rest of your computer is dark")) { choice(m.config.style ?? "", [("", T.r("Follow the device")), ("dark", T.r("On")), ("light", T.r("Off"))]) { m.config.style = $0.isEmpty ? nil : $0; m.look() } }
                    Line(T.r("Language"), T.r("The language of this app and its icon")) { choice(m.config.language ?? "", [("", T.r("Follow the device"))] + T.names.map { ($0.0, $0.1) }) { l in T.set(l.isEmpty ? nil : l); m.config.language = l.isEmpty ? nil : l } }
                }
                Section {
                    Line(T.r("Space used"), T.r("Right-click a landscape to remove it")) { Text(n.used).foregroundColor(.secondary) }
                    Line("Dayscape \(VERSION)", m.asked) {
                        if let v = m.fresh { Button(T.r("Update to {}", v)) { m.update() }.buttonStyle(.borderedProminent) } else { Button(T.r("Check for updates")) { m.checkUpdate(true) } }
                    }
                    Line(T.r("Feedback"), T.r("What is good, what is wrong, or what do you miss?")) { Button(T.r("Write")) { m.sheet = .feedback } }
                    Line(String(T.r("Uninstall Dayscape…").dropLast()), T.r("Removes Dayscape, its themes and settings, and gives you your old wallpaper back")) { Button(T.r("Remove")) { m.askRemove() } }
                }
            }.formStyle(.grouped)
            if !m.message.isEmpty { Text(m.message).font(.callout).foregroundColor(.orange).fixedSize(horizontal: false, vertical: true).padding(.horizontal, 20).padding(.bottom, 14) }
        }
        .frame(width: 520, height: 620)
        .onAppear { m.asked = ""; let k = m.themes.count; DispatchQueue.global().async { let b = ByteCountFormatter.string(fromByteCount: Int64(Store.bytes()), countStyle: .file); DispatchQueue.main.async { n.used = T.r("{} themes · {}", "\(k)", b) } } }
    }
}
extension Model {
    /// While Dayscape is on it starts with the Mac, unless you said no. Asked for once: switch it off here or in the Mac's own settings and it stays off.
    func startWithMac() {
        guard config.on, config.login == nil, Bundle.main.bundlePath.contains("/Applications/") else { return }
        if SMAppService.mainApp.status != .enabled { do { try SMAppService.mainApp.register() } catch { return } }      // not now: again next time
        config.login = true
    }
    /// Turned off: then there is nothing to start for. Turned on again, it starts with the Mac again.
    func stopWithMac() {
        guard config.login == true else { return }
        try? SMAppService.mainApp.unregister(); config.login = nil
    }
    func atLogin(_ on: Bool) {
        do { if on { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() } } catch { message = T.r("macOS didn't allow it. Move Dayscape to Applications and try again."); return }
        config.login = on; objectWillChange.send()
    }
}

// MARK: - feedback: write and send, right here. No account needed
struct Feedback: View {
    @ObservedObject var m: Model
    @StateObject private var n = Note()
    var info: String { let v = ProcessInfo.processInfo.operatingSystemVersion; return "Dayscape \(VERSION) · macOS \(v.majorVersion).\(v.minorVersion).\(v.patchVersion)" }
    static func body(_ f: [(String, String)]) -> Data {
        let ok = CharacterSet(charactersIn: "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._~")
        return Data(f.map { $0.0 + "=" + ($0.1.addingPercentEncoding(withAllowedCharacters: ok) ?? "") }.joined(separator: "&").utf8)
    }
    func send() {
        n.state = 1
        var r = URLRequest(url: URL(string: "https://docs.google.com/forms/d/e/1FAIpQLSe7X_HzXuIap6lzgyjodCYf02c7m1qS-5pnpk7knbPGpCjZXg/formResponse")!, timeoutInterval: 20)
        r.httpMethod = "POST"; r.setValue("Dayscape", forHTTPHeaderField: "User-Agent"); r.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type")
        r.httpBody = Self.body([("entry.508560297", String(n.text.trimmingCharacters(in: .whitespacesAndNewlines).prefix(5000))), ("entry.200887520", String(n.who.prefix(200))), ("entry.988882601", info)])
        URLSession.shared.dataTask(with: r) { _, resp, _ in DispatchQueue.main.async { n.state = (resp as? HTTPURLResponse)?.statusCode == 200 ? 2 : 3 } }.resume()
    }
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(T.r("Feedback")).font(.title2.bold())
            if n.state == 2 { Text(T.r("Thank you! Your feedback has been sent")).frame(maxWidth: .infinity, minHeight: 120) } else {
                Text(T.r("What is good, what is wrong, or what do you miss?"))
                TextEditor(text: $n.text).font(.body).frame(height: 150).padding(6).background(Color(nsColor: .textBackgroundColor), in: RoundedRectangle(cornerRadius: 8)).overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(Color.primary.opacity(0.15)))
                TextField(T.r("Email or Discord, if you want an answer (optional)"), text: $n.who).textFieldStyle(.roundedBorder)
                Text(T.r("Also sent: {}", info)).font(.caption).foregroundColor(.secondary)
                if n.state == 3 { Text(T.r("Couldn't send – check your internet connection")).font(.callout).foregroundColor(.orange) }
            }
            HStack {
                Spacer(); Button(n.state == 2 ? T.r("Close") : T.r("Cancel")) { m.sheet = nil }.keyboardShortcut(.cancelAction)
                if n.state != 2 { Button(T.r("Send"), action: send).keyboardShortcut(.defaultAction).disabled(n.state == 1 || n.text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty) }
            }
        }.padding(20).frame(width: 460)
    }
}

// MARK: - several photos become a landscape
struct OwnPic: Identifiable { let url: URL; var time: String; var id: URL { url }
    init(url: URL) { self.url = url; time = Own.taken(url).map(clock) ?? "" }
    var seconds: Double? { let v = time.split(whereSeparator: { ":.".contains($0) }).compactMap { Int($0) }; return v.count == 2 && (0..<24).contains(v[0]) && (0..<60).contains(v[1]) ? Double(v[0] * 3600 + v[1] * 60) : nil }
}
struct OwnSheet: View {
    @ObservedObject var m: Model
    let start: [OwnPic]
    @StateObject private var n = Note()
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(T.r("Your own pictures")).font(.title2.bold())
            TextField(T.r("Name"), text: $n.name).textFieldStyle(.roundedBorder)
            Text(n.times ? T.r("Type when each picture comes on, for example 07:30") : T.r("Drag the pictures into the order you want, from sunrise to night")).font(.callout).foregroundColor(.secondary)
            List {
                ForEach($n.items) { $p in
                    HStack(spacing: 12) {
                        Pic(url: p.url, side: 320).frame(width: 96, height: 54).clipShape(RoundedRectangle(cornerRadius: 6))
                        Text(p.url.lastPathComponent).lineLimit(1).truncationMode(.middle); Spacer()
                        if n.times { TextField("07:30", text: $p.time).textFieldStyle(.roundedBorder).frame(width: 66).multilineTextAlignment(.center) }
                        else { Text([T.r("Sunrise"), T.r("Day"), T.r("Sunset"), T.r("Night")][Own.part(n.items.firstIndex { $0.id == p.id } ?? 0, n.items.count)]).foregroundColor(.secondary) }
                        Button { n.items.removeAll { $0.id == p.id } } label: { Image(systemName: "xmark.circle.fill").foregroundColor(.secondary) }.buttonStyle(.plain).disabled(n.items.count < 3).help(T.r("Leave this picture out"))
                    }.padding(.vertical, 3)
                }.onMove { n.items.move(fromOffsets: $0, toOffset: $1) }
            }.frame(height: 320)
            Toggle(T.r("My own times"), isOn: $n.times).help(T.r("You choose when each picture comes on"))
            if n.bad { Text(T.r("Each picture needs its own time, for example 07:30")).font(.callout).foregroundColor(.orange) }
            HStack { Spacer(); Button(T.r("Cancel")) { m.sheet = nil }.keyboardShortcut(.cancelAction); Button(T.r("Create theme"), action: make).keyboardShortcut(.defaultAction) }
        }
        .padding(20).frame(width: 520)
        .onAppear {
            n.items = start
            guard let one = n.items.first else { return }
            let dir = one.url.deletingLastPathComponent().lastPathComponent; n.name = ["Downloads", "Desktop", "Pictures", ""].contains(dir) ? T.r("My pictures") : dir
            let s = n.items.compactMap { $0.seconds }; n.times = s.count == n.items.count && Set(s).count == s.count
        }
    }
    func make() {
        let s = n.items.map { $0.seconds }
        if n.times { n.bad = s.contains { $0 == nil } || Set(s.compactMap { $0 }).count != s.count; if n.bad { return } }
        let us = n.items.map { $0.url }, typed = n.name.trimmingCharacters(in: .whitespaces), title = typed.isEmpty ? T.r("My pictures") : typed, t = n.times ? s.map { $0! } : nil
        m.sheet = nil; m.bring([URL(fileURLWithPath: "/" + title.replacingOccurrences(of: "/", with: "-"))]) { _, step in try Own.photos(title, us, t, step) }
    }
}
