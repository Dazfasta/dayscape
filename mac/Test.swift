// Only in test builds (build.sh test): fetches a landscape and photographs the window, never touches the wallpaper.
#if TEST
import SwiftUI
import AppKit
/// Fetches a landscape for real: stopped on the way, carried on, made to wait, and then all of it.  --pull (with DAYSCAPE_HOME elsewhere)
func pullproof() {
    setlinebuf(stdout)
    let l = Landscape.all.first { $0.key == "everbay" }!, part = Store.themes.appendingPathComponent(".part-" + l.key), begun = Date()
    func check(_ ok: Bool, _ what: String) { print(ok ? "OK  " : "FEL ", what, String(format: "%.1f s", Date().timeIntervalSince(begun))); if !ok { exit(1) } }
    DispatchQueue.global().asyncAfter(deadline: .now() + 600) { print("FEL  too slow"); exit(1) }
    var one: Fetch?, two: Fetch?, stopping = false
    one = Fetch(l, progress: { p, _ in DispatchQueue.main.async { if p > 0.2, !stopping { stopping = true; one?.cancel() } } }, done: { e in
        let had = Puller.soFar(part); check(e == "" && had > 50_000_000, "stopped with \(had / 1_000_000) MB kept")
        let again = Date(); var first = -1.0, waited = false
        two = Fetch(l, hold: { let t = Date().timeIntervalSince(again); return t > 1.5 && t < 5 }, progress: { p, words in DispatchQueue.main.async {
            if p > 0, first < 0 { first = p }; if words == T.r("Waiting for the one you picked…") { waited = true } } }, done: { e in
            check(e == nil, "all of it here \(e ?? "")"); check(first > 0.15, "carried on from \(Int(first * 100)) %")
            print(waited ? "OK   waited for the other one" : "--   was done before it had to wait")
            let t = Theme.load(Store.themes.appendingPathComponent(l.id)); check(t?.entries.count == 95 && t?.edition == Landscape.edition(l.name), "95 pictures")
            check(!FileManager.default.fileExists(atPath: part.path), "nothing left behind"); _ = two; exit(0)
        })
    })
    RunLoop.main.run()
}
/// The first pictures come within seconds, can be used, and the rest replaces them.  --start (with DAYSCAPE_HOME elsewhere)
func startproof() {
    setlinebuf(stdout)
    let l = Landscape.all.first { $0.key == "everbay" }!, begun = Date(), home = Store.themes.appendingPathComponent(l.id)
    func check(_ ok: Bool, _ what: String) { print(ok ? "OK  " : "FEL ", what, String(format: "%.1f s", Date().timeIntervalSince(begun))); if !ok { exit(1) } }
    DispatchQueue.global().asyncAfter(deadline: .now() + 600) { print("FEL  too slow"); exit(1) }
    var f: Fetch?, small: Theme?, top = 0.0
    let p = Store.guess()
    f = Fetch(l, place: p, started: {
        small = Theme.load(home); check(small?.starter == true && (4...6).contains(small!.entries.count) && small!.edition == 0, "started with \(small?.entries ?? [])")
        let day0 = Calendar.current.startOfDay(for: Date()), ms = small!.moments(day0, p.lat, p.lon), now = Date().timeIntervalSince(day0)
        check((0..<small!.count).allSatisfy { NSImage(contentsOf: small!.image($0))?.size.width ?? 0 > 0 && NSImage(contentsOf: small!.small($0)) != nil }, "every picture opens")
        print("     now:", small!.entries[Theme.pick(ms, now).pic], " noon and night:", small!.entries[small!.noonAndNight.0], small!.entries[small!.noonAndNight.1], " title:", small!.title, " keys:", small!.keys(ms).count)
        let q = small!.blend(ms, now, 3600); check(q.a == q.b, "no slow fade between them"); top = 0
    }, progress: { p, _ in DispatchQueue.main.async { top = max(top, p) } }, done: { e in
        check(e == nil && small != nil, "all of it here \(e ?? "")")
        let t = Theme.load(home); check(t?.entries.count == 95 && t?.starter == false && t?.edition == Landscape.edition(l.name), "95 pictures")
        check(small!.entries.allSatisfy { t!.entries.contains($0) }, "the first ones are among them")
        let m = Model(), k = small!.count - 1
        m.config.held = ["a": Held(theme: l.id, pic: k), "b": Held(theme: "another", pic: 3), "c": Held(theme: l.id, pic: 77)]; m.relock(l.id, small)
        check(m.config.held?["a"].map { t!.entries[$0.pic] } == small!.entries[k] && m.config.held?["b"]?.pic == 3 && m.config.held?["c"] == nil, "a stopped screen keeps its light"); m.config.held = nil
        check((try? FileManager.default.contentsOfDirectory(atPath: Store.themes.path))?.filter { $0.hasPrefix(".") }.isEmpty == true, "nothing left behind"); _ = f; exit(0)
    })
    RunLoop.main.run()
}
func memory() -> Int { var i = task_vm_info_data_t(); var n = mach_msg_type_number_t(MemoryLayout<task_vm_info_data_t>.size / 4)
    _ = withUnsafeMutablePointer(to: &i) { $0.withMemoryRebound(to: integer_t.self, capacity: Int(n)) { task_info(mach_task_self_, task_flavor_t(TASK_VM_INFO), $0, &n) } }; return Int(i.phys_footprint) / 1_000_000 }
func selftest() {
    setlinebuf(stdout)
    let app = NSApplication.shared; app.setActivationPolicy(.accessory)
    let big = CommandLine.arguments.contains("small") ? NSSize(width: 560, height: 700) : NSSize(width: 820, height: 860)
    let shots: [(String, (Model) -> Void)] = [
        ("tom", { $0.themes = [] }),
        ("laddar", { $0.themes = []; $0.getting = ["dayscape-fjord": 0.42, "dayscape-fuji": 0.1]; $0.doing = ["dayscape-fjord": "183 of 435 MB", "dayscape-fuji": "No connection, trying again…"] }),
        ("resten", { m in m.preview = m.themes.first?.id; m.config.theme = m.preview; m.config.on = true; m.at = 11 * 3600; if let t = m.themes.first { m.getting = [t.id: 0.42]; m.doing = [t.id: "183 of 435 MB"] } }),
        ("val", { m in m.preview = m.themes.first?.id; m.config.theme = m.preview; m.config.on = true; m.at = 14.6 * 3600 }),
        ("skarmar", { m in let k = { (n: String, x: Double, y: Double, w: Double, h: Double, b: Bool) in Mon(key: n, name: n, frame: CGRect(x: x, y: y, width: w, height: h), builtin: b) }
            m.mons = [k("Built-in Display", 0, 0, 1470, 956, true), k("Studio Display", 1470, 0, 2560, 1440, false)]; m.config.on = true; m.config.theme = m.themes.first?.id; m.preview = m.config.theme
            m.config.alone = ["Built-in Display"]; m.choose("Studio Display"); m.at = 12 * 3600 }),
        ("egna", { m in m.adding = ("Lake", 0.37); m.fresh = "0.1.9"; m.preview = m.themes.first { !$0.light }?.id; m.config.theme = m.preview; m.config.on = true; m.at = 15 * 3600 }),
        ("spelar", { m in m.preview = m.themes.first?.id; m.config.theme = m.preview; m.config.on = true; m.at = 6 * 3600; m.play() })]
    func next(_ k: Int) {
        guard k < shots.count else { exit(0) }
        let m = Model(); shots[k].1(m)
        let w = makeWindow(m); w.setContentSize(big); w.setFrameOrigin(NSPoint(x: -4000, y: -4000)); w.orderBack(nil)
        DispatchQueue.main.asyncAfter(deadline: .now() + 3.5) {
            let v = w.contentView!.superview!, r = v.bitmapImageRepForCachingDisplay(in: v.bounds)!; v.cacheDisplay(in: v.bounds, to: r)
            try! r.representation(using: .png, properties: [:])!.write(to: Store.dir.appendingPathComponent(shots[k].0 + ".png"))
            print(shots[k].0, memory(), "MB"); w.close(); next(k + 1)
        }
    }
    let m = Model(); m.config.on = true; m.message = ""
    let two = { (n: String, x: Double) in Mon(key: n, name: n, frame: CGRect(x: x, y: 0, width: 1470, height: 956), builtin: false) }, real = m.mons      // another landscape every day, on one screen and on two
    let count = Set(m.themes.map { $0.id }).count; var was: String?
    for each in [true, false] {
        m.config.shuffle = true; m.config.oneForAll = each ? nil : true; m.mons = [two("B", 1470), two("A", 0)]; var good = count > 1, seen = Set<String>()
        for d in 740_000..<(740_000 + count) { m.today(d); let a = Engine.themeID(m.config, "A")!, b = Engine.themeID(m.config, "B")!; good = good && (a != b) == each && a != was; was = a; seen.insert(b) }
        print(good && seen.count > 1 ? "OK  " : "FEL ", "nytt varje dag, olika per skärm: \(each), \(seen.count) av \(count)")
        if each { m.use(m.themes[0].id); print(m.config.shuffle == nil ? "OK  " : "FEL ", "eget val stänger av") }
    }
    m.config.shuffle = true; m.config.oneForAll = nil; _ = real
    let sheets: [(String, AnyView)] = [("installningar", AnyView(Settings(m: m))), ("feedback", AnyView(Feedback(m: m))), ("egnabilder", AnyView(OwnSheet(m: m, start: (CommandLine.arguments.dropFirst(3)).map { OwnPic(url: URL(fileURLWithPath: $0)) })))]
    func sheet(_ k: Int) {
        guard k < sheets.count else { return next(0) }
        let w = NSWindow(contentRect: .zero, styleMask: [.titled], backing: .buffered, defer: false); w.isReleasedWhenClosed = false; w.contentViewController = NSHostingController(rootView: sheets[k].1); w.setFrameOrigin(NSPoint(x: -4000, y: -4000)); w.orderBack(nil)
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) {
            let v = w.contentView!.superview!, r = v.bitmapImageRepForCachingDisplay(in: v.bounds)!; v.cacheDisplay(in: v.bounds, to: r)
            try! r.representation(using: .png, properties: [:])!.write(to: Store.dir.appendingPathComponent(sheets[k].0 + ".png")); w.close(); sheet(k + 1)
        }
    }
    sheet(0); app.run()
}
/// Browse between the landscapes in the window and photograph the preview all the way: does it fade, and how soon does it start?
func browse() {
    setlinebuf(stdout); let app = NSApplication.shared; app.setActivationPolicy(.accessory)
    let m = Model(); m.preview = m.themes.first?.id; m.at = 12 * 3600; m.ready(); let w = makeWindow(m); w.setContentSize(NSSize(width: 820, height: 860)); w.setFrameOrigin(NSPoint(x: -700, y: 40)); w.orderBack(nil)
    let v = w.contentView!; var k = 0
    func col(_ x: Double, _ y: Double) -> Int { x > 400 ? one(x, y) + one(300, 210) + one(480, 90) : one(x, y) }
    func one(_ x: Double, _ y: Double) -> Int {
        let r = NSRect(x: x, y: v.isFlipped ? y : v.bounds.height - y, width: 4, height: 4), b = v.bitmapImageRepForCachingDisplay(in: r)!; v.cacheDisplay(in: r, to: b)
        let c = b.colorAt(x: 1, y: 1)!.usingColorSpace(.sRGB)!; return Int((c.redComponent + c.greenComponent + c.blueComponent) * 255)
    }
    let acts: [(String, () -> Void)] = m.themes.dropFirst().map { t in ("landskap " + t.name, { m.preview = t.id }) } + [("tid 21:00", { m.at = 21 * 3600 }), ("tid 09:30", { m.at = 9.5 * 3600 }), ("första landskapet", { m.preview = m.themes.first?.id })]
    func go() {
        guard k < acts.count else { exit(0) }
        let (n, a) = acts[k]; k += 1; var big = [col(410, 150)], strip = [col(80, 520)], first = 0.0, hitch = 0.0, last = Date(); let t0 = Date(); a()
        Timer.scheduledTimer(withTimeInterval: 0.012, repeats: true) { t in
            hitch = max(hitch, Date().timeIntervalSince(last)); let x = col(410, 150), y = col(80, 520); last = Date()
            if x != big.last { if first == 0 { first = Date().timeIntervalSince(t0) }; big.append(x) }; if y != strip.last { strip.append(y) }
            if Date().timeIntervalSince(t0) > 1.1 { t.invalidate(); print(String(format: "%@: börjar %.0f ms, hack %.0f ms", n, first * 1000, hitch * 1000), "stor", big, "remsa", strip, memory(), "MB"); go() }
        }
    }
    DispatchQueue.main.asyncAfter(deadline: .now() + 2.5) { go() }; app.run()
}
/// What the veil really looks like on the screen, moment by moment (only our own window is photographed).
func veil() {
    setlinebuf(stdout); let app = NSApplication.shared; app.setActivationPolicy(.accessory)
    typealias F = @convention(c) (CGRect, UInt32, UInt32, UInt32) -> Unmanaged<CGImage>?
    let f = unsafeBitCast(dlsym(dlopen(nil, RTLD_NOW), "CGWindowListCreateImage"), to: F.self), s = NSScreen.main!, before = NSWorkspace.shared.desktopImageURL(for: s)!, im = Veil.open(before)
    DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) {
        let t0 = Date(); Veil.show(before, im, s) { print("bytet sker", Int(Date().timeIntervalSince(t0) * 1000), "ms") }
        let w = Veil.on[s.key]!.win
        Timer.scheduledTimer(withTimeInterval: 0.05, repeats: true) { _ in
            var a = -1; if let i = f(CGRect(x: 700, y: 400, width: 8, height: 8), 8, UInt32(w.windowNumber), 0)?.takeRetainedValue() {
                var px = [UInt8](repeating: 0, count: 4); CGContext(data: &px, width: 1, height: 1, bitsPerComponent: 8, bytesPerRow: 4, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)?.draw(i, in: CGRect(x: 0, y: 0, width: 1, height: 1)); a = Int(px[3]) }
            print(Int(Date().timeIntervalSince(t0) * 1000), "ms täckning", a, "lager", w.contentView?.layer?.presentation()?.opacity ?? -1, w.isVisible)
            if Date().timeIntervalSince(t0) > 2.4 { exit(0) }
        }
    }
    app.run()
}
/// Everything that needs no window: files in, times out.  --proof HEIC PHOTO PHOTO PHOTO DDW
func proof() {
    func ok(_ n: String, _ v: Bool) { print(v ? "OK  " : "FEL ", n) }
    let a = CommandLine.arguments.dropFirst(2).map { URL(fileURLWithPath: $0) }, day0 = Calendar.current.startOfDay(for: Date()), lat = 59.33, lon = 18.05
    func try_(_ n: String, _ f: () throws -> String) -> Theme? {
        let t0 = Date(); var last = 0.0; _ = last
        do { let id = try f(); let t = Theme.load(Store.themes.appendingPathComponent(id)); let ms = t!.moments(day0, lat, lon); last = Date().timeIntervalSince(t0)
            ok("\(n): \(t!.name) \(t!.kind) \(t!.count) bilder, \(ms.count) byten, \(String(format: "%.1f", last)) s, dag/natt \(t!.noonAndNight)", t!.count > 1 && ms.count > 1); return t } catch { ok("\(n): \(error.localizedDescription)", false); return nil }
    }
    var steps = 0
    _ = try_("heic") { try Own.heic(a[0]) { _ in steps += 1 } }; ok("procent \(steps)", steps > 1)
    _ = try_("ett foto") { try Own.one(a[1]) { _ in } }
    let three = Model.sorted(Array(a[1...3])); ok("ordning " + three.map { $0.lastPathComponent }.joined(separator: " "), true)
    _ = try_("flera foton") { try Own.photos("Mina", three, nil) { _ in } }
    _ = try_("egna tider") { try Own.photos("Mina", three, [6 * 3600, 12 * 3600, 21 * 3600]) { _ in } }
    _ = try_("ddw") { try Own.ddw(a[4]) { _ in } }
    do { _ = try Own.heic(a[1]) { _ in }; ok("fel fil avvisas", false) } catch { ok("fel fil avvisas: " + error.localizedDescription, true) }
    for t in Store.allThemes() {
        let ms = t.moments(day0, lat, lon)
        print("TID", t.id, ms.map { "\($0.pic):\(Int($0.at))" }.prefix(12).joined(separator: " "))
        for slow in [3600.0, 1200, 0] {                    // the fade must never jump: small steps, and the right picture in the end
            var sec = 0.0, n = 0, bad = 0, prev = Engine.look(t, ms, 86399, slow)
            while sec < 86400 { let r = Engine.lookNow(t, ms, sec, slow); if r.look.step > 0, prev.a == r.look.a, prev.b == r.look.b, r.look.step - prev.step > 1 { bad += 1 }; prev = r.look; n += 1; sec += r.left }
            ok("\(t.id) toning \(Int(slow)): \(n) byten på ett dygn, hopp \(bad)", bad == 0)
        }
    }
    let t0 = Date(); for t in Store.allThemes() { _ = Engine.lookNow(t, t.moments(day0, lat, lon), 43200, 3600) }; print("räknetid \(Int(Date().timeIntervalSince(t0) * 1000)) ms")
    var gone: [String] = []; for l in T.order { T.set(l); if T.r("Settings") == "Settings" { gone.append(l) } }; ok("språk", gone.isEmpty); T.set("sv"); print(T.r("Sunrise {} · Sunset {}", "08:45", "14:50"))
    ok("version", Updater.newer("0.1.10", "0.1.9") && !Updater.newer("0.1.8", "0.1.8"))
    print(String(data: Feedback.body([("a", "å&b=c d\n")]), encoding: .utf8)!)
    let g = DispatchSemaphore(value: 0); var got: (String?, Bool) = (nil, false)
    DispatchQueue.global().async { DispatchQueue.main.async { Updater.newest(true) { got = ($0, $1); g.signal() } } }
    let end = Date().addingTimeInterval(10); while g.wait(timeout: .now()) != .success, Date() < end { RunLoop.main.run(until: Date().addingTimeInterval(0.05)) }
    ok("uppdatering: svar \(got.1), nyare \(got.0 ?? "ingen")", got.1)
}
/// The sun drawn into the pictures listed in FOLDER/list.txt ("name entry"), with FOLDER/sun.txt and sunmask.png.  --sun FOLDER
func sunproof() {
    let d = URL(fileURLWithPath: CommandLine.arguments[2])
    let place = ((try? String(contentsOf: d.appendingPathComponent("sun.txt"))) ?? "").split(separator: ",").compactMap { Double($0) }
    for l in ((try? String(contentsOf: d.appendingPathComponent("list.txt"))) ?? "").split(separator: "\n") {
        let p = l.split(separator: " ").map(String.init)
        print(p[0], Fit.sun(d.appendingPathComponent("\(p[0]).jpg"), p[1], place, d.appendingPathComponent("sunmask.png"), d.appendingPathComponent("\(p[0])-ut.jpg")))
    }
}

/// The moon: the same numbers as on Linux, pictures of it, and no hops through the night.  --moon FOLDER
func moonproof() {
    let day0 = Calendar.current.startOfDay(for: Date()), lat = 59.33, lon = 18.07, out = URL(fileURLWithPath: CommandLine.arguments[2])
    for (n, s) in [("fullmåne 24 dec 01:28", 1_798_075_680.0), ("förmörkelse 12 aug 17:46", 1_786_556_760), ("halvmåne 26 jan 04:47", 1_769_402_820)] { print(n, Moon.position(Date(timeIntervalSince1970: s), lat, lon)) }
    for l in (try? String(contentsOf: out.appendingPathComponent("in.txt")))?.split(separator: "\n") ?? [] {      // the same answers as on Linux: second, lat, lon
        let f = l.split(separator: " ").map { Double($0)! }; print("kod", Moon.code(Date(timeIntervalSince1970: f[0]), 0, f[1], f[2]))
    }
    for t in Store.allThemes() where !t.moon.isEmpty {
        let ms = t.moments(day0, lat, lon), sky = { (x: Double) -> Int in Moon.code(day0, x, lat, lon) }
        var sec = 0.0, n = 0, bad = 0, prev = Engine.look(t, ms, 0, 3600, sky)
        while sec < 86400 { let r = Engine.lookNow(t, ms, sec, 3600, sky); if Moon.isDay(r.look.moon) == Moon.isDay(prev.moon), abs(r.look.moon % 9 - prev.moon % 9) > 1 { bad += 1 }; prev = r.look; n += 1; sec += r.left }
        print(bad == 0 ? "OK  " : "FEL ", t.id, "byten", n, "hopp", bad)
        let pics = [t.noonAndNight.1, t.noonAndNight.1, t.noonAndNight.1, t.noonAndNight.0]
        for (k, code) in [2721968, 42443, 6078617, 84518].enumerated() {
            let a = out.appendingPathComponent("\(t.id)-a.jpg"), b = out.appendingPathComponent("\(t.id)-\(k).jpg")
            _ = Fit.make(t.image(pics[k]), a, CGSize(width: 1440, height: 810)); print(Fit.moon(a, code, t.moon, b)); try? FileManager.default.removeItem(at: a)
        }
    }
    let t0 = Date(); if let t = Store.allThemes().first(where: { !$0.moon.isEmpty }) { let ms = t.moments(day0, lat, lon); for _ in 0..<10 { _ = Engine.lookNow(t, ms, 80000, 3600) { Moon.code(day0, $0, lat, lon) } } }
    print("räknetid", Int(Date().timeIntervalSince(t0) * 100), "ms")
}
/// The real thing: how long from a click until the new wallpaper starts to show, and until macOS has it. Puts the old one back.
func swap() {
    setlinebuf(stdout); let app = NSApplication.shared; app.setActivationPolicy(.accessory)
    let s = NSScreen.main!, before = NSWorkspace.shared.desktopImageURL(for: s)!, m = Model(); m.screen = s.key; print("före", before.lastPathComponent)
    let ids = m.themes.map { $0.id }; var k = 0
    func go() {
        guard k < ids.count * 2 else { NSWorkspace.shared.desktopImageURL(for: s).map { print("nu", $0.lastPathComponent) }
            m.engine.putBack(m.config); try? NSWorkspace.shared.setDesktopImageURL(before, for: s, options: [.imageScaling: NSImageScaling.scaleProportionallyUpOrDown.rawValue, .allowClipping: true])
            DispatchQueue.main.asyncAfter(deadline: .now() + 2) { print("tillbaka", NSWorkspace.shared.desktopImageURL(for: s)!.lastPathComponent, "slöjor", Veil.on.count); exit(0) }; return }
        let id = ids[k % ids.count], t0 = Date(); var seen: Double?, hitch = 0.0, last = Date(); k += 1; m.use(id)
        Timer.scheduledTimer(withTimeInterval: 0.004, repeats: true) { t in
            hitch = max(hitch, Date().timeIntervalSince(last)); last = Date()
            if seen == nil, Veil.on[s.key]?.url.lastPathComponent.hasPrefix(id) == true { seen = Date().timeIntervalSince(t0) }
            if NSWorkspace.shared.desktopImageURL(for: s)?.lastPathComponent.hasPrefix(id) == true || Date().timeIntervalSince(t0) > 6 {
                t.invalidate(); print(String(format: "%@ syns efter %.0f ms, klart %.0f ms, längsta hack %.0f ms, %d MB", id, (seen ?? 9) * 1000, Date().timeIntervalSince(t0) * 1000, hitch * 1000, memory()))
                DispatchQueue.main.asyncAfter(deadline: .now() + 1.8) { go() }
            }
        }
    }
    DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { go() }; app.run()
}

/// The same landscape on several screens: the parts of the moon's way, and two pictures of it.  --share FOLDER
func shareproof() {
    let day0 = Date(timeIntervalSince1970: 1_797_980_400), lat = 59.33, lon = 18.05, out = URL(fileURLWithPath: CommandLine.arguments[2])
    let at = { (x: CGFloat) in CGRect(x: x, y: 0, width: 100, height: 100) }
    let two = Moon.shares([("b", at(100), "t"), ("a", at(0), "t"), ("c", at(200), "u")]); print("delar", two["a"]!, two["b"]!, two["c"] == nil)
    var last: [Int: Int] = [:], hops = 0, same = 0
    for m in stride(from: 0.0, to: 86400, by: 120) {
        let c = Moon.code(day0, m, lat, lon), w = [0, 1].map { Moon.share(c, (k: $0, of: 2)) }, step = 9 * 42 * 24 * 10 * 5
        if c % 9 == 0 { last = [:]; if w != [c, c] { print("FEL utan måne") }; continue }
        if w[0] == w[1] || w[0] % step != c % step { same += 1 }
        for k in 0...1 { if let l = last[k], l != w[k] / step, abs(l - w[k] / step) > 1, m != 0 { hops += 1; print("hopp", m, l, w[k] / step) }; last[k] = w[k] / step }
    }
    print("hopp", hops, "lika", same)
    if let t = Store.allThemes().first(where: { $0.id == "dayscape-everbay" }) {
        let pic = t.moments(day0, lat, lon).last { $0.at <= 79200 }!.pic
        for k in 0...1 {
            let a = out.appendingPathComponent("s\(k)a.jpg"), b = out.appendingPathComponent("s\(k).jpg")
            print(Fit.make(t.image(pic), a, CGSize(width: 1280, height: 720)), Fit.moon(a, Moon.share(Moon.code(day0, 79200, lat, lon), (k: k, of: 2)), t.moon, b))
        }
    }
}
/// The window's own buttons: pictures of them, clicks on each, and clicks beside them with the landscapes scrolled in underneath.  --lights
func lights() {
    setlinebuf(stdout); let app = NSApplication.shared; app.setActivationPolicy(.regular)
    typealias F = @convention(c) (CGRect, UInt32, UInt32, UInt32) -> Unmanaged<CGImage>?
    let f = unsafeBitCast(dlsym(dlopen(nil, RTLD_NOW), "CGWindowListCreateImage"), to: F.self), m = Model(); m.preview = m.themes.first?.id; m.config.theme = m.preview; m.at = 12 * 3600; m.ready()
    let w = makeWindow(m); w.center(); w.makeKeyAndOrderFront(nil); app.activate(ignoringOtherApps: true)
    func shot(_ n: String) { if let i = f(.null, 8, UInt32(w.windowNumber), 1)?.takeRetainedValue() { try? NSBitmapImageRep(cgImage: i).representation(using: .png, properties: [:])?.write(to: Store.dir.appendingPathComponent(n + ".png")) } }
    func click(_ x: CGFloat, _ y: CGFloat) {
        let p = NSPoint(x: x, y: w.frame.height - y)
        for t in [NSEvent.EventType.leftMouseDown, .leftMouseUp] { let e = NSEvent.mouseEvent(with: t, location: p, modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime, windowNumber: w.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: 1)!; if t == .leftMouseDown { NSApp.postEvent(NSEvent.mouseEvent(with: .leftMouseUp, location: p, modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime, windowNumber: w.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: 0)!, atStart: false); NSApp.sendEvent(e) } }
    }
    func scroller(_ v: NSView) -> NSScrollView? { (v as? NSScrollView) ?? v.subviews.lazy.compactMap(scroller).first }
    let was = (m.config.theme, m.preview, m.at), size = w.frame.size
    var hold: CGFloat?      // the real pointer is somewhere else and would let go at once
    Timer.scheduledTimer(withTimeInterval: 0.02, repeats: true) { _ in if let h = hold, Near.shared.x != h { print("satt", h); Near.shared.x = h } }
    var steps: [(Double, () -> Void)] = [
        (2.5, { shot("vila") }), (0.1, { hold = 45 }), (0.8, { shot("nara"); hold = 75 }), (0.8, { shot("nara2"); hold = nil; Near.shared.x = nil }),
        (0.3, { let s = scroller(w.contentView!)!; s.contentView.scroll(to: NSPoint(x: 0, y: 700)); s.reflectScrolledClipView(s.contentView) }), (0.8, { shot("bladdrad") })]
    for (x, y) in [(2.0, 30.0), (30, 1), (30, 46), (60, 50), (90, 56), (99, 22), (112, 40), (105, 56)] { steps.append((0.25, { click(x, y) })) }
    steps += [(0.6, { print(m.config.theme == was.0 && m.preview == was.1 && m.at == was.2 && m.getting.isEmpty && w.isVisible && !w.isMiniaturized ? "OK   " : "FEL  ", "miss bredvid ändrar inget") }),
        (0.2, { click(20, 9) }), (0.2, {}), (0.3, { print(w.isVisible ? "FEL  " : "OK   ", "stäng"); w.makeKeyAndOrderFront(nil) }),
        (0.8, { click(72, 22) }), (1.2, { print(w.frame.size != size ? "OK   " : "FEL  ", "maximera", w.frame.size); click(72, 22) }), (1.2, { print(w.frame.size == size ? "OK   " : "FEL  ", "tillbaka") }),
        (0.3, { click(44, 30) }), (1.5, { print(w.isMiniaturized ? "OK   " : "FEL  ", "minimera"); exit(0) })]
    func go(_ k: Int) { guard k < steps.count else { return }; DispatchQueue.main.asyncAfter(deadline: .now() + steps[k].0) { steps[k].1(); go(k + 1) } }
    go(0); app.run()
}
/// One screen day and the other night: what the choices become, and the window's own pictures of it. Never touches the wallpaper.  --split
func split() {
    setlinebuf(stdout); let app = NSApplication.shared; app.setActivationPolicy(.accessory)
    let m = Model(), ok = { (b: Bool, t: String) in print(b ? "OK   " : "FEL  ", t) }
    let k = { (n: String, x: Double) in Mon(key: n, name: n, frame: CGRect(x: x, y: 0, width: 2560, height: 1440), builtin: false) }
    m.mons = [k("A", 0), k("B", 2560)]; m.config.on = true; m.config.same = true; m.config.screens = [:]; m.config.held = nil; m.config.theme = m.themes.first { !$0.moon.isEmpty }?.id; m.preview = m.config.theme
    func shot(_ n: String, _ then: @escaping () -> Void) {
        let w = makeWindow(m); w.setContentSize(NSSize(width: 820, height: 560)); w.setFrameOrigin(NSPoint(x: -4000, y: -4000)); w.orderBack(nil)
        DispatchQueue.main.asyncAfter(deadline: .now() + 3) {
            let v = w.contentView!.superview!, r = v.bitmapImageRepForCachingDisplay(in: v.bounds)!; v.cacheDisplay(in: v.bounds, to: r)
            try! r.representation(using: .png, properties: [:])!.write(to: Store.dir.appendingPathComponent(n + ".png")); w.close(); then()
        }
    }
    m.choose("A"); m.at = 12 * 3600; m.stopHere(); let a = m.config.held?["A"]
    ok(a != nil && m.config.held?["B"] == nil, "A stannar på dag, B följer solen")
    shot("dag") {
        m.choose("B"); m.at = 23 * 3600; m.stopHere(); let b = m.config.held?["B"]
        ok(m.config.held?["A"] == a && b != nil && b!.pic != a!.pic, "B natt, A orörd: \(a!.pic) och \(b!.pic)")
        ok(b?.moon == Moon.code(Calendar.current.startOfDay(for: Date()), 23 * 3600, m.place.lat, m.place.lon), "månen följer med: \(b?.moon ?? -1)")
        shot("dagnatt") {
            m.choose("A"); ok(abs(m.at - 12 * 3600) < 1800, "reglaget går tillbaka till A:s tid"); m.automatic(); ok(m.config.held?["A"] == nil && m.config.held?["B"] == b, "Automatiskt släpper bara A")
            m.sameEverywhere("B"); ok(m.config.same && m.config.held?["*"] == b, "samma på alla: båda natt"); exit(0)
        }
    }
    app.run()
}
/// The Settings window's own picture, then everything is removed from DAYSCAPE_HOME. Run it on a copy of the app.  --gone
func gone() {
    setlinebuf(stdout); let app = NSApplication.shared; app.setActivationPolicy(.accessory); let m = Model(); m.config.on = false; T.set("sv"); m.look()
    let w = NSWindow(contentRect: NSRect(x: -4000, y: -4000, width: 520, height: 1250), styleMask: [.titled], backing: .buffered, defer: false)
    w.contentView = NSHostingView(rootView: Settings(m: m).frame(height: 1250)); w.setContentSize(NSSize(width: 520, height: 1250)); w.setFrameOrigin(NSPoint(x: -4000, y: -4000)); w.orderBack(nil)
    DispatchQueue.main.asyncAfter(deadline: .now() + 2) {
        func roll(_ v: NSView) { if let s = v as? NSScrollView, let d = s.documentView { d.scroll(NSPoint(x: 0, y: d.isFlipped ? d.frame.height : 0)); s.displayIfNeeded() }; v.subviews.forEach(roll) }
        let v = w.contentView!; roll(v); let r = v.bitmapImageRepForCachingDisplay(in: v.bounds)!; v.cacheDisplay(in: v.bounds, to: r)
        try! r.representation(using: .png, properties: [:])!.write(to: Store.dir.deletingLastPathComponent().appendingPathComponent("settings.png"))
        print("mapp före:", FileManager.default.fileExists(atPath: Store.dir.path)); m.removeAll()
    }
    app.run()
}
/// The login picture: is a stuck macOS noticed, and only once? (nothing real is touched)
func loginproof() {
    let ok = { (b: Bool, t: String) in print(b ? "OK   " : "FEL  ", t) }, pic = NSWorkspace.shared.desktopImageURL(for: NSScreen.screens[0])!
    print("nu", pic.lastPathComponent, LoginPicture.user, LoginPicture.saved(pic, LoginPicture.user) as Any)
    ok(LoginPicture.saved(pic, LoginPicture.user) == true, "macOS har sparat rätt bild")
    ok(LoginPicture.saved(URL(fileURLWithPath: "/x/something-else.jpg"), LoginPicture.user) == false, "fel bild märks")
    var n = 0; LoginPicture.help = { n += 1 }; let t = Date(), wrong = URL(fileURLWithPath: "/x/something-else.jpg")
    LoginPicture.check(pic, t); ok(n == 0, "rätt bild: inget görs")
    LoginPicture.check(wrong, t); LoginPicture.check(wrong, t.addingTimeInterval(300)); ok(n == 1, "fel bild: hjälper en gång")
    LoginPicture.check(wrong, t.addingTimeInterval(2000)); ok(n == 2, "igen efter en halvtimme")
    LoginPicture.folder = "/nowhere"; LoginPicture.check(wrong, t.addingTimeInterval(9000)); ok(n == 2, "ingen fil: inget görs")
}
/// While the line is dragged the desktop shows the preview: a window of its own over each screen, gone again afterwards.  --live
func liveproof() {
    setlinebuf(stdout); let app = NSApplication.shared; app.setActivationPolicy(.accessory)
    typealias F = @convention(c) (CGRect, UInt32, UInt32, UInt32) -> Unmanaged<CGImage>?
    let f = unsafeBitCast(dlsym(dlopen(nil, RTLD_NOW), "CGWindowListCreateImage"), to: F.self), m = Model(), ok = { (b: Bool, t: String) in print(b ? "OK   " : "FEL  ", t) }
    m.config.on = true; m.config.same = true; m.config.alone = []; m.config.held = nil; m.config.theme = m.themes.first { !$0.moon.isEmpty }?.id; m.preview = m.config.theme; m.at = 12 * 3600; m.ready()
    let level = Int(CGWindowLevelForKey(.desktopWindow)) + 1, mine = { NSApp.windows.filter { $0.level.rawValue == level && $0.isVisible } }
    // only the window's own content is read, never anything else on the screen
    func look(_ w: NSWindow) -> (Double, [Double]) {
        guard let i = f(.null, 8, UInt32(w.windowNumber), 1)?.takeRetainedValue() else { return (-1, []) }
        let r = NSBitmapImageRep(cgImage: i); var v: [Double] = []
        for y in 0..<9 { for x in 0..<16 { let c = r.colorAt(x: r.pixelsWide * (2 * x + 1) / 32, y: r.pixelsHigh * (2 * y + 1) / 18)!.usingColorSpace(.deviceRGB)!; v.append(Double(c.redComponent + c.greenComponent + c.blueComponent) / 3) } }
        return (v.reduce(0, +) / Double(v.count), v)
    }
    var day: (Double, [Double]) = (0, []), t0 = Date()
    func after(_ s: Double, _ go: @escaping () -> Void) { DispatchQueue.main.asyncAfter(deadline: .now() + s, execute: go) }
    after(2) {
        m.held = true; Live.follow(m)
        after(1.5) {
            let w = mine(); ok(w.count == NSScreen.screens.count, "en ruta per skärm: \(w.count) av \(NSScreen.screens.count)")
            guard let one = w.first else { exit(1) }
            ok(w.allSatisfy { $0.ignoresMouseEvents && $0.alphaValue > 0.99 }, "klick går igenom, helt synlig"); day = look(one); ok(day.0 > 0.02, "dagbilden syns: \(String(format: "%.2f", day.0))")
            m.at = 23 * 3600; Live.follow(m)
            after(1.2) {
                let n = look(one); let diff = zip(day.1, n.1).map { abs($0 - $1) }.reduce(0, +) / Double(max(1, day.1.count)); ok(diff > 0.03 && n.0 < day.0, "följer reglaget till natt: \(String(format: "%.2f", n.0)), skillnad \(String(format: "%.2f", diff))")
                ok(mine().count == w.count, "samma rutor, inga nya")
                m.held = false; t0 = Date(); Live.leave(m)
                after(1) { m.held = true; Live.follow(m); after(0.6) { ok(mine().count == w.count, "drar igen mitt i uttoningen: rutan finns kvar"); m.held = false; t0 = Date(); Live.leave(m)
                    Timer.scheduledTimer(withTimeInterval: 0.2, repeats: true) { _ in let d = Date().timeIntervalSince(t0); if mine().isEmpty || d > 16 { ok(mine().isEmpty, "borta efter \(String(format: "%.1f", d)) s"); exit(0) } } } }
            }
        }
    }
    app.run()
}
#endif
