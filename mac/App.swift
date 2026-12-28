// Dayscape for macOS: the window and the menu bar icon.
import SwiftUI
import AppKit
import CoreLocation
import ServiceManagement

/// How many somebody is waiting for. Asked from the downloads' own queues.
final class Waited {
    private var n = 0; private let lock = NSLock()
    func add(_ k: Int) { lock.lock(); n += k; lock.unlock() }
    var any: Bool { lock.lock(); defer { lock.unlock() }; return n > 0 }
}

final class Model: ObservableObject {
    var gone = false                      // being removed: nothing is written any more
    @Published var config = Store.load() { didSet { if !gone { Store.save(config) } } }
    @Published var themes = Store.allThemes()
    @Published var getting: [String: Double] = [:]        // landscape -> how far the download is
    @Published var doing: [String: String] = [:]          // … and in words: "45 of 409 MB"
    @Published var message = ""
    @Published var screen = ""                            // the screen you are choosing for
    @Published var preview: String?                       // the landscape shown large
    @Published var at = Model.nowSeconds()                // the time of day in the preview
    @Published var query = ""
    @Published var picking = false                        // the city list is open
    @Published var held = false                           // the line is under your finger
    @Published var playing = false                        // the whole day in ten seconds, only here in the window
    @Published var mons: [Mon] = Mon.now()
    @Published var sheet: Sheet?                          // settings, feedback or your own pictures
    @Published var adding: (name: String, at: Double)?    // your own pictures on their way in
    @Published var fresh: String?                         // a newer Dayscape
    @Published var updating: Double?
    @Published var asked = ""                             // what "Check for updates" answered
    private var reel: Timer?, playFrom = 0.0, playStart = Date(), days: [String: [(at: Double, pic: Int)]] = [:]
    private var fetches: [String: Fetch] = [:], wanted: String?
    private let first = Waited()                          // landscapes somebody clicked: they go before the ones that renew themselves
    lazy var engine = Engine(config: { [unowned self] in self.config }, theme: { [unowned self] id in self.themes.first { $0.id == id } },
                             remember: { [unowned self] b in self.config.before = b })
    var changed: () -> Void = {}

    init() {
        if config.place == nil { config.place = Store.guess() }
        T.set(config.language); look()
        engine.newDay = { [weak self] d in self?.today(d) }
        lightAgain()
    }
    static func nowSeconds() -> Double { Date().timeIntervalSince(Calendar.current.startOfDay(for: Date())) }
    var place: Place { config.place ?? Store.guess() }

    func chosen(_ id: String) -> Bool {
        config.on && (config.same ? config.theme == id : Engine.themeID(config, screen) == id)
    }
    /// The preview's landscape, and whether the wallpaper has been stopped at one of its pictures.
    var shown: Theme? { themes.first { $0.id == preview } ?? themes.first }
    private var spot: String { config.same || screen.isEmpty ? "*" : screen }
    var stopped: Bool { config.held?[spot] != nil }
    func moments(_ t: Theme) -> [(at: Double, pic: Int)] {        // asked for at every step of the slider: worked out once a day
        let day0 = Calendar.current.startOfDay(for: Date()), k = "\(t.id) \(t.stamp) \(day0.timeIntervalSince1970) \(place.lat) \(place.lon)"
        if let d = days[k] { return d }
        if days.count > 12 { days = [:] }
        let d = t.moments(day0, place.lat, place.lon); days[k] = d; return d
    }
    func blend(_ t: Theme, _ sec: Double) -> (a: Int, b: Int, f: Double, long: Double) { t.blend(moments(t), sec, config.slow) }
    /// The moon as it is at that time of day, 0 when there is none to see.
    func moon(_ t: Theme, _ sec: Double, on key: String) -> Int { t.moon.isEmpty || !config.moon(on: key) ? 0 : Moon.share(Moon.code(Calendar.current.startOfDay(for: Date()), sec, place.lat, place.lon), part(key)) }
    func moon(_ t: Theme, _ h: Held, on key: String) -> Int { t.moon.isEmpty || !config.moon(on: key) ? 0 : Moon.share(h.moon ?? 0, part(key)) }
    /// Which part of the moon's way is this screen's, when others show the same landscape?
    private func part(_ key: String) -> (k: Int, of: Int)? {
        guard mons.count > 1 else { return nil }
        var has: [(key: String, frame: CGRect, theme: String)] = []
        for s in mons where !(config.alone ?? []).contains(s.key) && config.moon(on: s.key) { if let t = theme(on: s.key), !t.moon.isEmpty { has.append((key: s.key, frame: s.frame, theme: t.id)) } }
        return Moon.shares(has)[key]
    }
    // MARK: your screens
    func theme(on key: String) -> Theme? {
        if config.same || key == screen || !config.on { return shown }
        return themes.first { $0.id == Engine.themeID(config, key) } ?? shown
    }
    /// Click on a screen: what you pick next is for that one alone.
    func choose(_ key: String) {
        stopPlay()
        if config.same, let h = config.held?["*"] { config.held = Dictionary(uniqueKeysWithValues: mons.map { ($0.key, h) }) }
        config.same = false; screen = key
        preview = Engine.themeID(config, key) ?? preview; lookThere()
    }
    func sameEverywhere(_ key: String) {
        stopPlay()
        config.theme = Engine.themeID(config, key) ?? preview; config.held = config.held?[config.same ? "*" : key].map { ["*": $0] }
        if config.shuffle == true { config.oneForAll = true }           // tomorrow's too
        config.same = true; config.screens = [:]; preview = config.theme; engine.update(); lookThere()
    }
    /// The slider where this screen is: now, or where it was stopped.
    /// Every landscape's picture for right now, made ready before you click: then browsing never waits.
    func ready() {
        let sec = Model.nowSeconds(), us = themes.flatMap { t -> [URL] in let q = blend(t, sec); return [t.small(q.a), t.small(q.b)] }
        DispatchQueue.global(qos: .utility).async { _ = us.first.map { Pics.load($0, 48) }; for u in us { for side in [960, 48] { _ = Pics.load(u, side) } } }
    }
    func lookThere() {
        at = Model.nowSeconds()
        if let h = config.held?[spot], let t = shown, h.theme == t.id, let k = moments(t).first(where: { $0.pic == h.pic }) { at = k.at }
    }
    func play() {
        guard shown != nil else { return }
        playFrom = at; playStart = Date(); playing = true
        let r = Timer(timeInterval: 1 / 40, repeats: true) { [weak self] _ in
            guard let self = self else { return }
            let gone = Date().timeIntervalSince(self.playStart)
            if gone >= 10 { self.stopPlay() } else { self.at = (self.playFrom + gone * 8640).truncatingRemainder(dividingBy: 86400) }
        }
        RunLoop.main.add(r, forMode: .common); reel = r
    }
    func stopPlay() { guard playing else { return }; reel?.invalidate(); reel = nil; playing = false; at = playFrom }
    /// You let go of the line or clicked a picture: the wallpaper stays there until you press Automatic.
    func stopHere() {
        stopPlay()
        guard config.on, let t = shown, chosen(t.id) else { return }
        config.held = (config.held ?? [:]).merging([spot: Held(theme: t.id, pic: t.light ? Theme.pick(moments(t), at).pic : { $0.f < 0.5 ? $0.a : $0.b }(blend(t, at)), moon: t.moon.isEmpty ? nil : Moon.code(Calendar.current.startOfDay(for: Date()), at, place.lat, place.lon))]) { $1 }
        engine.update()
    }
    /// This screen keeps its own wallpaper – or follows the sun again, remembering what it shows now for later.
    func leaveAlone(_ key: String, _ on: Bool) {
        if !on { config.before[key] = nil }
        config.alone = (config.alone ?? []).filter { $0 != key } + (on ? [key] : [])
        engine.update()
    }
    func automatic() { stopPlay(); at = Model.nowSeconds(); config.held?[spot] = nil; engine.update() }
    func use(_ id: String) {
        stopPlay()
        config.alone = config.alone?.filter { $0 != screen || config.same }          // you just chose one for it
        wanted = nil                                      // your own choice wins over a download that finishes later
        guard themes.contains(where: { $0.id == id }) else { return }
        config.shuffle = nil                              // choosing one yourself beats the daily pick
        if config.same || screen.isEmpty { config.theme = id } else {
            config.screens[screen] = id; if config.theme == nil { config.theme = id }
        }
        config.held?[spot] = nil; at = Model.nowSeconds()
        config.on = true; startWithMac(); engine.update(); changed()
    }
    func turn(_ on: Bool) {
        if on, config.theme == nil { config.theme = themes.first?.id }
        guard !on || config.theme != nil else { message = T.r("Pick a landscape first."); return }
        config.on = on; startWithMac()
        if on { engine.update() } else { stopWithMac(); engine.putBack(config); config.before = [:] }
        changed()
    }
    /// Everything goes: the landscapes, the settings and the app itself. The old wallpaper comes back first.
    func askRemove() {
        let a = NSAlert(); a.messageText = String(T.r("Uninstall Dayscape…").dropLast()) + "?"
        a.informativeText = T.r("Dayscape goes away with all its themes and settings, and your old wallpaper comes back. Your own photos are not touched.")
        a.addButton(withTitle: T.r("Remove")).hasDestructiveAction = true; a.addButton(withTitle: T.r("Cancel"))
        let go = { [weak self] (r: NSApplication.ModalResponse) in if r == .alertFirstButtonReturn { self?.removeAll() } }
        if let w = NSApp.keyWindow { a.beginSheetModal(for: w, completionHandler: go) } else { go(a.runModal()) }
    }
    func removeAll() {
        fetches.values.forEach { $0.cancel() }
        if config.on { turn(false) }
        try? SMAppService.mainApp.unregister()
        gone = true
        try? FileManager.default.removeItem(at: Store.dir)
        if let id = Bundle.main.bundleIdentifier { UserDefaults.standard.removePersistentDomain(forName: id) }
        try? FileManager.default.trashItem(at: Bundle.main.bundleURL, resultingItemURL: nil)
        NSApp.terminate(nil)
    }
    private var renewed: Set<String> = []                  // asked for once per run
    // older pictures are replaced by themselves, one landscape at a time
    func renew() {
        guard fetches.isEmpty, let l = Landscape.all.first(where: { l in !renewed.contains(l.id) && themes.contains { $0.id == l.id && $0.ours && $0.edition < Landscape.edition($0.name) } }) else { return }
        renewed.insert(l.id); get(l, picked: false)
    }
    func renewAgain() { renewed = []; renew() }
    func get(_ l: Landscape, picked: Bool = true) {
        guard fetches[l.id] == nil else { return }
        let had = themes.contains { $0.id == l.id }; var early = false        // new pictures for one you have: it stays where it is used
        getting[l.id] = 0; doing[l.id] = T.r("Connecting…"); message = ""; if picked { first.add(1) }; if !had { wanted = l.id }
        let begun = Waited()
        fetches[l.id] = Fetch(l, place: place, hold: { [first] in (!picked || begun.any) && first.any }, started: { [weak self] in        // the first pictures are here: up on the screen with it, the rest comes after
            guard let self = self, self.fetches[l.id] != nil else { return }
            early = true; begun.add(1); if picked { self.first.add(-1) }
            self.reload()
            if self.wanted == l.id { self.preview = l.id; self.use(l.id) }
        }, progress: { p, words in DispatchQueue.main.async { [weak self] in
            guard let self = self, self.getting[l.id] != nil else { return }
            if self.getting[l.id] != p { self.getting[l.id] = p }; if self.doing[l.id] != words { self.doing[l.id] = words } } }, done: { [weak self] err in
            guard let self = self else { return }
            if picked, !early { self.first.add(-1) }
            let was = self.themes.first { $0.id == l.id }
            self.fetches[l.id] = nil; self.getting[l.id] = nil; self.doing[l.id] = nil
            defer { DispatchQueue.main.asyncAfter(deadline: .now() + 2) { [weak self] in self?.renew() } }
            if let e = err { self.message = e; if e.isEmpty { self.renewed.insert(l.id) }; return }      // stopped by you: not again by itself until the next start
            self.reload()
            if had || early { self.relock(l.id, was); self.engine.update() }
            else if self.wanted == l.id { self.preview = l.id; self.use(l.id) }      // several at once: only the last one you picked goes up
        })
    }
    /// A landscape got more pictures, so they have new numbers: a screen that was stopped at one stays at the same light, the others follow the sun.
    func relock(_ id: String, _ was: Theme?) {
        guard let old = was, let new = themes.first(where: { $0.id == id }), let held = config.held else { return }
        config.held = held.reduce(into: [:]) { out, one in
            var h = one.value
            if h.theme == id { guard old.starter, old.entries.indices.contains(h.pic), let k = new.entries.firstIndex(of: old.entries[h.pic]) else { return }; h.pic = k }
            out[one.key] = h
        }
    }
    func stop(_ l: Landscape) { fetches[l.id]?.cancel() }
    func remove(_ id: String) {
        if config.theme == id || config.screens.values.contains(id) { message = T.r("This landscape is in use. Pick another one first."); return }
        try? FileManager.default.trashItem(at: Store.themes.appendingPathComponent(id), resultingItemURL: nil)
        themes = Store.allThemes(); if preview == id { preview = nil }
    }
    func findPlace() {
        let q = query.trimmingCharacters(in: .whitespaces); if q.isEmpty { return }
        CLGeocoder().geocodeAddressString(q) { [weak self] hit, _ in
            guard let self = self else { return }
            guard let p = hit?.first, let l = p.location else { self.message = T.r("Couldn't find that place."); return }
            self.config.place = Place(name: p.locality ?? p.name ?? q, lat: l.coordinate.latitude, lon: l.coordinate.longitude)
            self.query = ""; self.message = ""; self.picking = false; self.engine.update()
        }
    }
}

// MARK: - small pictures, kept only while the window is open
final class Pics {
    static let cache: NSCache<NSString, NSImage> = { let c = NSCache<NSString, NSImage>(); c.countLimit = 120; c.totalCostLimit = 90_000_000; return c }()
    static let queue = DispatchQueue(label: "dayscape.pics", qos: .userInitiated), light = CIContext(options: [.cacheIntermediates: false])
    static func ready(_ u: URL, _ side: Int) -> NSImage? { cache.object(forKey: "\(side) \(u.absoluteString)" as NSString) }
    static func load(_ u: URL, _ side: Int) -> NSImage? {
        let k = "\(side) \(u.absoluteString)" as NSString
        if let i = cache.object(forKey: k) { return i }
        guard let d = u.isFileURL ? CGImageSourceCreateWithURL(u as CFURL, nil) : (try? Data(contentsOf: u)).flatMap({ CGImageSourceCreateWithData($0 as CFData, nil) }),
              let im = CGImageSourceCreateThumbnailAtIndex(d, 0, [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceThumbnailMaxPixelSize: side] as CFDictionary)
        else { return nil }
        let n = side <= 48 ? soft(im) : NSImage(cgImage: im, size: .zero); cache.setObject(n, forKey: k, cost: im.width * im.height * 4); return n
    }
}
/// Only the light of a picture, for behind the screens: blurred once, so nothing has to be blurred while it moves.
func soft(_ im: CGImage) -> NSImage {
    let small = CIImage(cgImage: im), big = small.clampedToExtent().applyingFilter("CIGaussianBlur", parameters: ["inputRadius": 3.2]).cropped(to: small.extent)
        .transformed(by: CGAffineTransform(scaleX: 6, y: 6)).clampedToExtent().applyingFilter("CIGaussianBlur", parameters: ["inputRadius": 7])
    let r = CGRect(x: 0, y: 0, width: im.width * 6, height: im.height * 6)
    guard let out = Pics.light.createCGImage(big, from: r) else { return NSImage(cgImage: im, size: .zero) }
    return NSImage(cgImage: out, size: .zero)
}
final class PicLoader: ObservableObject {
    @Published var pics: [(n: Int, image: NSImage)] = []
    private var want: URL?, n = 0
    func load(_ u: URL, _ side: Int) {
        if want == u { return }; want = u
        if let i = Pics.ready(u, side) { return show(i) }
        Pics.queue.async { [weak self] in
            guard self?.want == u else { return }                 // the slider has moved on already
            let i = Pics.load(u, side); DispatchQueue.main.async { if let s = self, s.want == u, let i = i { s.show(i) } }
        }
    }
    private func show(_ i: NSImage) {
        if pics.last?.image === i { return }
        n += 1; let me = n
        withAnimation(.easeInOut(duration: 0.3)) { pics.append((me, i)) }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.4) { [weak self] in self?.pics.removeAll { $0.n < me } }
    }
}
/// A new picture lies on top and fades in; the one below goes when it can't be seen any more. So nothing ever blinks or jumps.
let softly = AnyTransition.asymmetric(insertion: .opacity, removal: .identity)
struct Pic: View {
    let url: URL, side: Int
    @StateObject private var l = PicLoader()
    var body: some View {
        Color.gray.opacity(0.15).overlay {                 // the picture never pushes on what is around it
            ZStack {
                if l.pics.isEmpty, let i = Pics.ready(url, side) { Image(nsImage: i).resizable().aspectRatio(contentMode: .fill) }
                ForEach(l.pics, id: \.n) { Image(nsImage: $0.image).resizable().aspectRatio(contentMode: .fill).transition(softly) }
            }
        }.clipped()
        .onAppear { l.load(url, side) }
        .onChange(of: url) { l.load($0, side) }
    }
}
/// What the preview shows: the picture now and the one it is turning into. Going on to the next one is seamless;
/// another landscape, or another time of day, fades in over the one before.
final class Reel: ObservableObject {
    struct Frame { let n: Int; var key: String, theme: String, a: Int, b: Int, x: NSImage, y: NSImage?, f: Double, moon = 0, place: [Double] = [], land: Theme? = nil }
    @Published var frames: [Frame] = []
    static let time = 0.4
    var moon = 0                                          // … in the picture asked for last
    var now = false                                       // under your finger: no fading, exactly where the line is
    private var want = "", n = 0, jumped = Date.distantPast, asked = Set<URL>()
    func go(_ t: Theme, _ a: Int, _ b: Int, _ f: Double, _ side: Int) {
        let key = "\(t.id) \(t.stamp) \(a) \(b)"; want = key
        if frames.last?.key != key { take(key, t, a, b, f, side) }
        let c = t.count                                     // the ones coming next are fetched ahead
        for (i, u) in [a, b, (b + 1) % c, (b + 2) % c].map({ t.small($0) }).enumerated() where Pics.ready(u, side) == nil && !asked.contains(u) {
            asked.insert(u)                                 // the one you are waiting for goes ahead of everything else
            DispatchQueue.global(qos: i < 2 ? .userInteractive : .utility).async { [weak self] in _ = Pics.load(u, side); DispatchQueue.main.async { guard let s = self else { return }; s.asked.remove(u); if s.want == key, s.frames.last?.key != key || s.frames.last?.y == nil { s.take(key, t, a, b, f, side) } } }
        }
    }
    private func take(_ key: String, _ t: Theme, _ a: Int, _ b: Int, _ f: Double, _ side: Int) {
        guard let x = Pics.ready(t.small(a), side) else { return }          // until it is here, the one before stays
        let y = a == b ? nil : Pics.ready(t.small(b), side)
        if let o = frames.last {
            let next = o.theme == t.id && !Set([a, b]).isDisjoint(with: [o.a, o.b]), quick = now || Date().timeIntervalSince(jumped) < 0.12      // dragging fast
            if !next { jumped = Date() }
            if next || quick { frames[frames.count - 1] = Frame(n: o.n, key: key, theme: t.id, a: a, b: b, x: x, y: y, f: f, moon: moon, place: t.moon, land: t); return }
        }
        n += 1; let me = n, new = Frame(n: me, key: key, theme: t.id, a: a, b: b, x: x, y: y, f: f, moon: moon, place: t.moon, land: t)
        if frames.isEmpty { frames = [new]; return }
        withAnimation(.easeInOut(duration: Self.time)) { frames.append(new) }
        DispatchQueue.main.asyncAfter(deadline: .now() + Self.time + 0.1) { [weak self] in self?.frames.removeAll { $0.n < me } }
    }
}
/// The sun over one of the preview's pictures: in the sky only, its glow faintly on the land too.
struct SunView: View {
    let theme: Theme?, pic: Int
    var body: some View {
        if let t = theme, t.shines(pic), let l = SunArt.look(t.entries[pic], t.sun), let sky = SunArt.sky(t.mask) {
            let ratio = CGFloat(sky.w) / CGFloat(sky.h), hid = SunArt.hiding(l, t.mask)
            GeometryReader { g in
                let w = max(g.size.width, g.size.height * ratio), h = w / ratio, r = CGFloat(l.r) * w
                let mid = CGPoint(x: (g.size.width - w) / 2 + CGFloat(l.x) * w, y: (g.size.height - h) / 2 + CGFloat(l.y) * h)
                let c = Color(red: l.glow[0], green: l.glow[1], blue: l.glow[2])
                let glow = { (a: Double) in
                    Circle().fill(RadialGradient(stops: [.init(color: c.opacity(a), location: 0), .init(color: c.opacity(a * 0.93), location: 0.15), .init(color: c.opacity(a * 0.48), location: 0.4),
                                                         .init(color: c.opacity(a * 0.17), location: 0.65), .init(color: c.opacity(0), location: 1)], center: .center, startRadius: 0, endRadius: 5.8 * r))
                        .frame(width: 11.6 * r, height: 11.6 * r).position(mid)
                }
                ZStack {
                    glow(l.strength * 0.176).blendMode(.screen)
                    ZStack {
                        glow(l.strength * 0.624)
                        if hid > 0.02, let rays = SunArt.rays {
                            Image(decorative: rays.white, scale: 1).resizable().interpolation(.high).colorMultiply(Color(red: l.disc[0], green: l.disc[1], blue: l.disc[2]))
                                .opacity(0.15 * hid).frame(width: 20 * r, height: 20 * r).position(mid).blendMode(.screen)
                        }
                        Circle().fill(Color(red: l.disc[0], green: l.disc[1], blue: l.disc[2]).opacity(l.solid)).frame(width: 2 * r, height: 2 * r).position(mid).blendMode(.lighten)
                    }
                    .mask(Image(decorative: sky.image, scale: 1).resizable().frame(width: w, height: h).position(x: g.size.width / 2, y: g.size.height / 2).luminanceToAlpha())
                }
            }.allowsHitTesting(false)
        }
    }
}
struct MoonView: View {
    let code: Int, place: [Double]
    var body: some View {
        GeometryReader { g in
            if Moon.dark(code) > 0 { Color(red: 0.02, green: 0.03, blue: 0.09).opacity(0.0375 * Double(Moon.dark(code))) }
            if code % 9 > 0, let p = Moon.spot(place, g.size, code), let i = Moon.image(code) {
                let w = Moon.water(code, place, g.size), s = Moon.shine(code)
                Path { q in for l in w.shapes { q.addLines(l); q.closeSubpath() } }.fill(Color(red: s[0], green: s[1], blue: s[2]).opacity(w.strength))
                Image(decorative: i, scale: 1).resizable().interpolation(.high).frame(width: 12 * p.r, height: 12 * p.r).position(x: p.x, y: p.y)
            }
        }
    }
}
struct Fade: View {
    private struct Ask: Equatable { let key: String, t: Theme, a: Int, b: Int, f: Double, moon: Int, now: Bool; static func == (l: Ask, r: Ask) -> Bool { l.key == r.key } }
    let t: Theme, a: Int, b: Int, f: Double, side: Int
    var moon = 0, now = false, sun = true
    @StateObject private var r = Reel()
    var body: some View {
        let key = "\(t.id) \(t.stamp) \(a) \(b)"
        Color(white: 0.09).overlay {
            ZStack {
                ForEach(r.frames, id: \.n) { q in
                    ZStack {
                        ZStack { Image(nsImage: q.x).resizable().aspectRatio(contentMode: .fill); if sun { SunView(theme: q.land, pic: q.a) } }
                        if let y = q.y { ZStack { Image(nsImage: y).resizable().aspectRatio(contentMode: .fill); if sun { SunView(theme: q.land, pic: q.b) } }.opacity(q.key == key ? f : q.f) }
                        MoonView(code: q.key == key ? moon : q.moon, place: q.place)
                    }.transition(softly)
                }
            }
        }.clipped()
        .onAppear { r.moon = moon; r.now = now; r.go(t, a, b, f, side) }
        // what onChange is handed, not what the view holds: inside the closure those are still the old ones, a step behind
        .onChange(of: Ask(key: key, t: t, a: a, b: b, f: f, moon: moon, now: now)) { q in r.moon = q.moon; r.now = q.now; r.go(q.t, q.a, q.b, q.f, side) }
    }
}
/// While you drag the line, the desktop itself shows what the preview shows, at once: the same pictures drawn by the same code, on a thin
/// window above Dayscape's own. When you let go, the sharp wallpaper fades in over it, and then it is gone.
enum Live {
    struct Desk: View {
        @ObservedObject var m: Model
        let key: String
        var body: some View {
            if let t = m.theme(on: key) { let q = m.blend(t, m.at); Fade(t: t, a: q.a, b: q.b, f: q.f, side: 960, moon: m.moon(t, m.at, on: key), now: m.held, sun: m.config.sun(on: key)).ignoresSafeArea() }
        }
    }
    private static var on: [String: NSWindow] = [:], job = 0
    static func follow(_ m: Model) {
        guard m.config.on, let t = m.shown, m.chosen(t.id) else { return }
        job += 1; let me = job
        for s in NSScreen.screens where on[s.key] == nil && !(m.config.alone ?? []).contains(s.key) && (m.config.same || m.mons.count < 2 || s.key == m.screen) {
            let w = NSWindow(contentRect: s.frame, styleMask: .borderless, backing: .buffered, defer: false)
            w.level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopWindow)) + 1)
            w.collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]; w.ignoresMouseEvents = true; w.isOpaque = false; w.backgroundColor = .clear
            w.hasShadow = false; w.isReleasedWhenClosed = false; w.animationBehavior = .none; w.isExcludedFromWindowsMenu = true
            w.contentView = NSHostingView(rootView: Desk(m: m, key: s.key)); w.setFrame(s.frame, display: true); w.alphaValue = 0; w.orderFront(nil); on[s.key] = w
            NSAnimationContext.runAnimationGroup { $0.duration = 0.12; w.animator().alphaValue = 1 }        // the first one comes softly
        }
        DispatchQueue.main.asyncAfter(deadline: .now() + 20) { if me == job { leave(m) } }                  // never forgotten there
    }
    static func leave(_ m: Model) {
        guard !on.isEmpty else { return }
        job += 1; let me = job, began = Date(); var ready: [String: Date] = [:]
        func look() {
            guard me == job else { return }                // you are dragging again
            for (k, w) in on {
                if m.engine.settled(k) { if ready[k] == nil { ready[k] = Date() } } else { ready[k] = nil }
                guard Date().timeIntervalSince(began) > 12 || ready[k].map({ Date().timeIntervalSince($0) > Veil.time + 0.2 }) == true else { continue }
                on[k] = nil
                NSAnimationContext.runAnimationGroup({ $0.duration = 0.25; w.animator().alphaValue = 0 }, completionHandler: { w.orderOut(nil); w.contentView = nil })
            }
            if !on.isEmpty { DispatchQueue.main.asyncAfter(deadline: .now() + 0.1, execute: look) }
        }
        look()
    }
}
struct NightHalf: Shape {
    func path(in r: CGRect) -> Path {
        Path { p in p.move(to: CGPoint(x: r.width * 0.58, y: 0)); p.addLine(to: CGPoint(x: r.width, y: 0))
            p.addLine(to: CGPoint(x: r.width, y: r.height)); p.addLine(to: CGPoint(x: r.width * 0.42, y: r.height)); p.closeSubpath() }
    }
}

// MARK: - the window
final class Hover: ObservableObject { @Published var on = false }
struct Card: View {
    @ObservedObject var m: Model
    @StateObject private var h = Hover()
    let id: String, name: String, land: Landscape?, theme: Theme?
    @ViewBuilder var picture: some View {                 // day on the left, night on the right
        ZStack {
            if let t = theme {
                Pic(url: t.small(t.noonAndNight.0), side: 640)
                Pic(url: t.small(t.noonAndNight.1), side: 640).clipShape(NightHalf())
            } else if let l = land {
                Pic(url: l.thumb("day"), side: 640)
                Pic(url: l.thumb("night"), side: 640).clipShape(NightHalf())
            }
        }
    }
    var body: some View {
        let on = m.chosen(id), p = m.getting[id]
        VStack(alignment: .leading, spacing: 6) {
            ZStack {
                if let p = p {                            // the picture lights up from left to right as it comes in
                    picture
                    if theme != nil {                     // in use already, the rest is on its way: only a line at the bottom
                        VStack(spacing: 4) {
                            Spacer()
                            Text(m.doing[id] ?? "").font(.caption.weight(.semibold)).monospacedDigit().lineLimit(1).foregroundColor(.white).shadow(color: .black, radius: 3)
                            GeometryReader { g in ZStack(alignment: .leading) { Color.black.opacity(0.45); Color.white.opacity(0.9).frame(width: g.size.width * p) } }.frame(height: 4).clipShape(Capsule())
                        }.padding(.horizontal, 14).padding(.bottom, 12)
                    } else {
                    GeometryReader { g in
                        Color.black.opacity(0.66).frame(width: g.size.width * (1 - p)).offset(x: g.size.width * p)
                        Color.white.opacity(0.9).frame(width: 2).offset(x: g.size.width * p - 1)
                    }.animation(.linear(duration: 0.25), value: p)
                    VStack(spacing: 2) {
                        Text("\(Int(p * 100)) %").font(.title.bold())
                        Text(m.doing[id] ?? "").font(.caption.weight(.semibold)).lineLimit(1).padding(.horizontal, 8)
                    }.monospacedDigit().foregroundColor(.white).shadow(color: .black.opacity(0.7), radius: 5)
                    }
                } else { picture }
            }
            .aspectRatio(16 / 9, contentMode: .fit).clipShape(RoundedRectangle(cornerRadius: 12))
            .overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(on ? Color.accentColor : Color.primary.opacity(0.08), lineWidth: on ? 3 : 1))
            .overlay { if p == nil, let l = land, let t = theme, t.edition < Landscape.edition(t.name) { NewPictures(m: m, l: l) } }
            .overlay(alignment: .topTrailing) {
                if p != nil, let l = land {
                    Button { m.stop(l) } label: { Image(systemName: "xmark.circle.fill").font(.title3).foregroundStyle(.white, .black.opacity(0.5)) }
                        .buttonStyle(.plain).padding(8).help(T.r("Stop the download"))
                }
            }
            HStack {
                Text(name).fontWeight(on ? .semibold : .regular)
                Spacer()
                if on { Image(systemName: "checkmark.circle.fill").foregroundColor(.accentColor) }
                else if theme == nil, p == nil, let l = land { Label("\(l.mb) MB", systemImage: "arrow.down.circle").font(.caption).foregroundColor(.secondary) }
            }
        }
        .scaleEffect(h.on ? 1.02 : 1).animation(.easeOut(duration: 0.15), value: h.on).onHover { h.on = $0 }
        .contentShape(Rectangle())
        .onTapGesture { if theme != nil { m.preview = id; m.use(id) } else if let l = land, p == nil { m.get(l) } }
        .help(theme != nil ? T.r("Use this landscape") : T.r("Download {} in 8K and use it", name) + "\n" + T.r("Made by Dayscape with AI, for every time of day"))
        .contextMenu { if theme != nil { Button(T.r("Move to Trash")) { m.remove(id) } } }
    }
}

/// The whole day as one line in the colours of the sky, with a knob on it.
struct DayLine: View {
    @ObservedObject var m: Model
    static func sky(_ alt: Double) -> Color {
        let c: [(Double, Double, Double, Double)] = [(-14, 0.07, 0.09, 0.26), (-7, 0.27, 0.19, 0.48), (-1, 0.93, 0.42, 0.36), (4, 0.99, 0.71, 0.40), (12, 0.52, 0.77, 0.97), (40, 0.36, 0.67, 0.98)]
        if alt <= c[0].0 { return Color(red: c[0].1, green: c[0].2, blue: c[0].3) }
        for i in 1..<c.count where alt <= c[i].0 {
            let a = c[i - 1], b = c[i], f = (alt - a.0) / (b.0 - a.0)
            return Color(red: a.1 + (b.1 - a.1) * f, green: a.2 + (b.2 - a.2) * f, blue: a.3 + (b.3 - a.3) * f)
        }
        return Color(red: c.last!.1, green: c.last!.2, blue: c.last!.3)
    }
    var body: some View {
        let day0 = Calendar.current.startOfDay(for: Date())
        let stops = (0...48).map { Gradient.Stop(color: Self.sky(Sun.altitude(day0.addingTimeInterval(Double($0) * 1800), m.place.lat, m.place.lon)), location: Double($0) / 48) }
        GeometryReader { g in
            let x = g.size.width * m.at / 86400
            ZStack(alignment: .leading) {
                Capsule().fill(LinearGradient(stops: stops, startPoint: .leading, endPoint: .trailing)).frame(height: 10)
                    .overlay(Capsule().strokeBorder(.white.opacity(0.35), lineWidth: 1))
                Circle().fill(.white).frame(width: 22, height: 22).shadow(color: .black.opacity(0.4), radius: 4, y: 1).offset(x: min(max(0, x - 11), g.size.width - 22))
            }
            .frame(height: g.size.height).contentShape(Rectangle())
            .gesture(DragGesture(minimumDistance: 0).onChanged { v in m.stopPlay(); m.held = true; m.at = min(86340, max(0, Double(v.location.x / g.size.width) * 86400)); Live.follow(m) }.onEnded { _ in m.held = false; m.stopHere(); Live.leave(m) })
        }
        .frame(height: 26).help(T.r("Drag to see the whole day. The wallpaper stays where you let go"))
        .accessibilityElement().accessibilityLabel(T.r("Time of day")).accessibilityValue(clock(m.at))
        .accessibilityAdjustableAction { m.at = min(86340, max(0, m.at + ($0 == .increment ? 1800 : -1800))) }
    }
}
func clock(_ s: Double) -> String { String(format: "%02d:%02d", Int(s) / 3600, Int(s) / 60 % 60) }

/// One of your screens, as macOS sees it.
struct Mon: Identifiable {
    let key: String, name: String, frame: CGRect, builtin: Bool
    var id: String { key }
    static func now() -> [Mon] {
        NSScreen.screens.map { s in
            let id = s.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? CGDirectDisplayID ?? 0
            return Mon(key: s.key, name: s.localizedName, frame: s.frame, builtin: CGDisplayIsBuiltin(id) != 0)
        }
    }
}

/// Your screens on their stands (or your MacBook), in front of the same light, softly blurred.
struct Stage: View {
    @ObservedObject var m: Model
    func places(_ size: CGSize) -> (row: Bool, at: [CGRect]) {
        let ms = m.mons, w = size.width - 60, h = size.height, by = ms.indices.sorted { ms[$0].frame.minX < ms[$1].frame.minX }
        let row = zip(by, by.dropFirst()).allSatisfy { ms[$0].frame.maxX <= ms[$1].frame.minX + 8 }
        var out = [CGRect](repeating: .zero, count: ms.count)
        if row {
            let gap: CGFloat = 30, gaps = gap * CGFloat(ms.count - 1), sum = ms.reduce(0) { $0 + $1.frame.width }
            let f = min((w - gaps) / sum, h / (ms.map { $0.frame.height }.max() ?? 1)); var x = (size.width - gaps - f * sum) / 2
            for i in by { let q = ms[i].frame; out[i] = CGRect(x: x, y: h - q.height * f, width: q.width * f, height: q.height * f); x += q.width * f + gap }
        } else {                                           // above each other or mixed: as they stand on your desk (macOS counts from the bottom)
            let all = ms.dropFirst().reduce(ms[0].frame) { $0.union($1.frame) }, f = min(w / all.width, h / all.height), ox = (size.width - all.width * f) / 2
            for (i, q) in ms.map({ $0.frame }).enumerated() { out[i] = CGRect(x: ox + (q.minX - all.minX) * f, y: (all.maxY - q.maxY) * f, width: q.width * f, height: q.height * f).insetBy(dx: 3, dy: 3) }
        }
        return (row, out)
    }
    @ViewBuilder func glass(_ s: Mon, _ side: Int) -> some View {
        if (m.config.alone ?? []).contains(s.key) {
            if let n = NSScreen.screens.first(where: { $0.key == s.key }), let u = NSWorkspace.shared.desktopImageURL(for: n) { Pic(url: u, side: side) } else { Color(white: 0.12) }
        } else if let t = m.theme(on: s.key) {
            if let h = m.config.held?[s.key], !m.config.same, s.key != m.screen, !m.playing, h.theme == t.id, h.pic < t.entries.count { Fade(t: t, a: h.pic, b: h.pic, f: 0, side: side, moon: m.moon(t, h, on: s.key), sun: m.config.sun(on: s.key)) }
            else {                                         // the line is the chosen screen's: the others stay as they are now
                let at = m.config.on && !m.config.same && m.mons.count > 1 && s.key != m.screen && !m.playing ? Model.nowSeconds() : m.at
                let q = m.blend(t, at); Fade(t: t, a: q.a, b: q.b, f: q.f, side: side, moon: m.moon(t, at, on: s.key), now: m.held, sun: m.config.sun(on: s.key))
            }
        }
    }
    var body: some View {
        GeometryReader { g in
            let p = places(g.size)
            ForEach(Array(m.mons.enumerated()), id: \.element.id) { i, s in
                let r = p.at[i], on = m.mons.count > 1 && !m.config.same && s.key == m.screen, alone = (m.config.alone ?? []).contains(s.key)
                ZStack(alignment: .topTrailing) {
                    glass(s, 960).clipShape(RoundedRectangle(cornerRadius: 6)).padding(5)
                    if m.mons.count > 1 {
                        Text(s.name + (alone ? " · " + T.r("left alone") : "")).font(.caption.bold()).lineLimit(1).foregroundColor(.white)
                            .padding(.horizontal, 10).padding(.vertical, 4).background(on ? Color.accentColor : .black.opacity(0.62), in: Capsule()).padding(12)
                    }
                }
                .frame(width: r.width, height: r.height).background(Color(white: 0.09), in: RoundedRectangle(cornerRadius: 11))
                .overlay(RoundedRectangle(cornerRadius: 11).strokeBorder(on ? Color.accentColor : .white.opacity(0.14), lineWidth: on ? 3 : 1))
                .background(alignment: .bottom) { if p.row { foot(s, r.width) } }
                .shadow(color: .black.opacity(0.45), radius: 14, y: 8)
                .contentShape(Rectangle())
                .onTapGesture { if m.mons.count > 1 { m.choose(s.key) } }
                .contextMenu {
                    if m.mons.count > 1 {
                        Button(T.r("Choose a landscape for {}", s.name)) { m.choose(s.key) }
                        if !alone { Button(T.r("Same on all screens")) { m.sameEverywhere(s.key) } }
                        Divider()
                    }
                    if m.mons.count > 1 || alone { Button(alone ? T.r("Follow the sun again") : T.r("Leave this screen alone")) { m.leaveAlone(s.key, !alone) } }
                    if !alone { let moon = m.config.moon(on: s.key); Button(moon ? T.r("Hide the moon") : T.r("Show the moon")) { m.showMoon(!moon, on: s.key) } }
                    if !alone { let sun = m.config.sun(on: s.key); Button(sun ? T.r("Hide the sun") : T.r("Show the sun")) { m.showSun(!sun, on: s.key) } }
                }
                .help(m.mons.count > 1 ? T.r("Click to choose a landscape just for this screen · Right-click for more") : T.r("Your desktop at the time below – every screen, as it will look"))
                .position(x: r.midX, y: r.midY)
            }
        }
    }
    /// A MacBook's lower half seen from the front, or a stand.
    @ViewBuilder func foot(_ s: Mon, _ w: CGFloat) -> some View {
        if s.builtin {
            UnevenBase().fill(LinearGradient(colors: [Color(white: 0.72), Color(white: 0.42)], startPoint: .top, endPoint: .bottom)).frame(width: w * 1.16, height: 11).offset(y: 10)
        } else {
            VStack(spacing: 0) { Color(white: 0.2).frame(width: 26, height: 13); Capsule().fill(Color(white: 0.27)).frame(width: 84, height: 5) }.offset(y: 17)
        }
    }
}
struct UnevenBase: Shape {
    func path(in r: CGRect) -> Path {
        Path { p in let c: CGFloat = 9
            p.move(to: CGPoint(x: 0, y: 0)); p.addLine(to: CGPoint(x: r.width, y: 0)); p.addQuadCurve(to: CGPoint(x: r.width - c * 2, y: r.height), control: CGPoint(x: r.width - 1, y: r.height))
            p.addLine(to: CGPoint(x: c * 2, y: r.height)); p.addQuadCurve(to: .zero, control: CGPoint(x: 1, y: r.height)); p.closeSubpath() }
    }
}

struct Donate: View {
    var body: some View {
        Button { NSWorkspace.shared.open(URL(string: "https://ko-fi.com/dazfasta")!) } label: {
            HStack(spacing: 6) { Image(systemName: "heart.fill").foregroundColor(Color(red: 1, green: 0.38, blue: 0.56)); Text(T.r("Donate")).fontWeight(.semibold) }
                .font(.callout).foregroundColor(.white).padding(.horizontal, 13).padding(.vertical, 6).background(.black.opacity(0.4), in: Capsule())
        }.buttonStyle(.plain).help(T.r("Dayscape is free. A small gift keeps it going"))
    }
}

/// The top of the window, from edge to edge.
struct Hero: View {
    @ObservedObject var m: Model
    var body: some View {
        if let t = m.shown {
            let q = m.blend(t, m.at)
            VStack(spacing: 0) {
                VStack(spacing: 0) {
                    HStack(spacing: 12) {
                        Spacer()
                        Donate(); Gear(m: m)
                        Text(m.config.on ? T.r("On") : T.r("Off")).font(.callout.weight(.semibold)).foregroundColor(.white)
                        Toggle("", isOn: Binding(get: { m.config.on }, set: { m.turn($0) })).toggleStyle(.switch).labelsHidden().help(T.r("Off puts your old wallpaper back"))
                    }.padding(.top, 12).padding(.trailing, 18)
                    Stage(m: m).padding(.top, 10).padding(.bottom, 32)
                    HStack(spacing: 9) {
                        Text(clock(m.at)).font(.title2.bold()).monospacedDigit()
                        Text(m.playing ? T.r("Playing your day") : !m.config.on ? t.title : m.stopped ? T.r("Stopped here") : t.title + " · " + T.r("follows the sun")).font(.callout).opacity(0.85)
                    }.foregroundColor(.white).padding(.horizontal, 15).padding(.vertical, 4).background(.black.opacity(0.5), in: Capsule()).padding(.bottom, 12)
                }
                .frame(height: 410).frame(maxWidth: .infinity)
                .background { ZStack { Fade(t: t, a: q.a, b: q.b, f: q.f, side: 48).scaleEffect(1.1); Color.black.opacity(0.36) }.clipped() }
                .clipped()
                HStack(alignment: .top, spacing: 12) {
                    Button { m.playing ? m.stopPlay() : m.play() } label: {
                        Image(systemName: m.playing ? "stop.fill" : "play.fill").font(.system(size: 15, weight: .bold)).foregroundColor(.white).frame(width: 38, height: 38).background(Color.accentColor, in: Circle())
                    }.buttonStyle(.plain).help(T.r("Play the whole day in ten seconds"))
                    Button { m.automatic() } label: {
                        Text(T.r("Automatic")).fontWeight(.semibold).padding(.horizontal, 16).frame(height: 38).background(m.stopped ? Color.primary.opacity(0.1) : Color.accentColor.opacity(0.22), in: Capsule())
                    }.buttonStyle(.plain).help(T.r("Back to now, and the wallpaper follows the sun"))
                    VStack(spacing: 2) { DayLine(m: m); SunTimes(m: m) }.padding(.top, 6)
                }.padding(.horizontal, 22).padding(.top, 16)
            }
        } else {
            ZStack(alignment: .bottomLeading) {
                Group {
                    Pic(url: Landscape.all[1].thumb("day"), side: 960)
                    Pic(url: Landscape.all[1].thumb("night"), side: 960).clipShape(NightHalf())
                }.frame(maxWidth: .infinity, maxHeight: .infinity).clipped()
                LinearGradient(colors: [.clear, .black.opacity(0.65)], startPoint: UnitPoint(x: 0.5, y: 0.45), endPoint: .bottom)
                VStack(alignment: .leading, spacing: 10) {
                    Text(T.r("Wallpapers that follow the sun")).font(.system(size: 30, weight: .bold))
                    Text(T.r("Click a landscape. It downloads and becomes your wallpaper.")).font(.title3).opacity(0.85)
                }.foregroundColor(.white).shadow(color: .black.opacity(0.45), radius: 6).padding(22)
            }
            .frame(height: 400).clipped().overlay(alignment: .topTrailing) { HStack(spacing: 12) { Donate(); Gear(m: m) }.padding(.top, 12).padding(.trailing, 18) }
        }
    }
}

struct SunTimes: View {
    @ObservedObject var m: Model
    var body: some View {
        let (rise, set) = Sun.times(Calendar.current.startOfDay(for: Date()), m.place.lat, m.place.lon)
        GeometryReader { g in
            if let r = rise { Label(clock(r), systemImage: "sunrise.fill").fixedSize().position(x: min(max(34, g.size.width * r / 86400), g.size.width - 34), y: 8) }
            if let s = set { Label(clock(s), systemImage: "sunset.fill").fixedSize().position(x: min(max(34, g.size.width * s / 86400), g.size.width - 34), y: 8) }
        }.frame(height: 16).font(.caption).monospacedDigit().opacity(0.9)
    }
}

/// The day in nine pictures. Click one and the wallpaper stays there.
struct Strip: View {
    @ObservedObject var m: Model
    let theme: Theme
    var body: some View {
        let ms = m.moments(theme), ks = theme.keys(ms)
        let gap = { (a: Double) -> Double in let d = abs(a - m.at); return min(d, 86400 - d) }
        let now = ks.min { gap($0.at) < gap($1.at) }?.pic
        HStack(spacing: 8) {
            ForEach(Array(ks.enumerated()), id: \.offset) { _, k in
                VStack(spacing: 4) {
                    Color.clear.aspectRatio(16 / 9, contentMode: .fit).overlay(Pic(url: theme.small(k.pic), side: 320)).clipShape(RoundedRectangle(cornerRadius: 7))
                        .overlay(RoundedRectangle(cornerRadius: 7).strokeBorder(k.pic == now ? Color.accentColor : .primary.opacity(0.1), lineWidth: k.pic == now ? 2.5 : 1))
                    Text(clock(k.at)).font(.caption).monospacedDigit().foregroundColor(k.pic == now ? .primary : .secondary)
                }.contentShape(Rectangle()).onTapGesture { m.at = k.at; m.stopHere() }.help(T.r("Stay at this picture"))
            }
        }
    }
}

struct PlacePicker: View {
    @ObservedObject var m: Model
    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(T.r("Where are you?")).font(.headline)
            Text(T.r("The sun rises and sets at different times in different places.")).font(.callout).foregroundColor(.secondary)
            TextField(T.r("Search for a city"), text: $m.query).textFieldStyle(.roundedBorder).onSubmit { m.findPlace() }
            Button { m.locate() } label: { Label(T.r("Find my location"), systemImage: "location") }.help(T.r("macOS asks you first. The place stays on your Mac"))
            if !m.message.isEmpty { Text(m.message).font(.callout).foregroundColor(.secondary) }
        }.padding(16).frame(width: 300)
    }
}

/// Close, minimise and maximise. They look like on any Mac until the pointer is on them: then a pane of glass comes up and they
/// grow, like the Dock. Each has a place of its own that never moves, so the one you aim at stays under the pointer.
/// The spot around them takes the clicks that miss, so they never reach a landscape that has scrolled in underneath.
final class Near: ObservableObject { static let shared = Near(); @Published var x: CGFloat?; static weak var win: NSWindow? }
struct Lights: View {
    @ObservedObject var near = Near.shared
    static let slot: CGFloat = 30, high: CGFloat = 38, rest: [CGFloat] = [5, -2, -9]      // at rest they stand closer together
    func size(_ i: Int) -> CGFloat {
        guard let x = near.x else { return 14 }
        let d = abs(x - (CGFloat(i) + 0.5) * Self.slot) / (Self.slot * 1.6)
        return 15 + 11 * (d < 1 ? (cos(d * .pi) + 1) / 2 : 0)
    }
    func press(_ i: Int) {
        guard let w = Near.win else { return }
        let full = w.styleMask.contains(.fullScreen)
        switch i {
        case 0: w.close()
        case 1: if full { w.toggleFullScreen(nil) } else { w.miniaturize(nil) }
        default: if full || NSEvent.modifierFlags.contains(.option) { w.toggleFullScreen(nil) } else { w.zoom(nil) }
        }
        near.x = nil
    }
    func light(_ i: Int, _ c: Color, _ sign: String, _ say: String) -> some View {
        Button { press(i) } label: {
            Circle().fill(c).overlay(Circle().strokeBorder(.black.opacity(0.14), lineWidth: 0.5))
                .overlay { Image(systemName: sign).font(.system(size: size(i) * 0.44, weight: .heavy)).foregroundColor(.black.opacity(0.62)).opacity(near.x == nil ? 0 : 1) }
                .frame(width: size(i), height: size(i)).offset(x: near.x == nil ? Self.rest[i] : 0).frame(width: Self.slot, height: Self.high).contentShape(Rectangle())
        }.buttonStyle(.plain).help(T.r(say)).accessibilityLabel(T.r(say))
    }
    var body: some View {
        HStack(spacing: 0) {
            light(0, Color(red: 1, green: 0.373, blue: 0.341), "xmark", "Close")
            light(1, Color(red: 0.996, green: 0.737, blue: 0.18), "minus", "Minimise")
            light(2, Color(red: 0.157, green: 0.784, blue: 0.251), "arrow.up.left.and.arrow.down.right", "Maximise")
        }
        .onContinuousHover { if case .active(let p) = $0 { near.x = p.x } else { near.x = nil } }
        .background { if near.x != nil { Color.clear.modifier(Glass()).padding(.horizontal, -2).padding(.vertical, 1).transition(.opacity.combined(with: .scale(scale: 0.86))) } }
        .animation(.spring(response: 0.28, dampingFraction: 0.72), value: near.x)
        .padding(.leading, 5).padding(.top, 3).padding(.trailing, 26).padding(.bottom, 20)
        .background(Grip())
    }
}
struct Glass: ViewModifier {
    func body(content: Content) -> some View {
        if #available(macOS 26.0, *) { content.glassEffect(.regular, in: Capsule()) }
        else { content.background(.ultraThinMaterial, in: Capsule()).overlay(Capsule().strokeBorder(.white.opacity(0.18), lineWidth: 1)) }
    }
}
/// Takes the clicks beside the buttons: drag it and the window moves, like any title bar.
struct Grip: NSViewRepresentable {
    final class V: NSView {
        override func mouseDown(with e: NSEvent) { if e.clickCount == 2 { window?.zoom(nil) } else { window?.performDrag(with: e) } }
        override func rightMouseDown(with e: NSEvent) {}
        override func acceptsFirstMouse(for e: NSEvent?) -> Bool { true }
    }
    func makeNSView(context: Context) -> V { V() }
    func updateNSView(_ v: V, context: Context) {}
}

struct Main: View {
    @ObservedObject var m: Model
    var body: some View {
        ScrollView {
            VStack(spacing: 0) {
                Hero(m: m)
                VStack(alignment: .leading, spacing: 14) {
                    if let t = m.shown { Strip(m: m, theme: t).padding(.bottom, 6) }
                    Text("Dayscape Originals 2026").font(.title2.bold()).help(T.r("Made by Dayscape with AI, for every time of day"))
                    LazyVGrid(columns: [GridItem(.adaptive(minimum: 220), spacing: 18)], spacing: 18) {
                        ForEach(Landscape.all) { l in Card(m: m, id: l.id, name: m.themes.first { $0.id == l.id }?.title ?? l.name, land: l, theme: m.themes.first { $0.id == l.id }).id("\(l.id) \(m.themes.first { $0.id == l.id }?.stamp ?? 0)") }
                        ForEach(m.themes.filter { t in t.ours && !Landscape.all.contains { $0.id == t.id } }) { t in Card(m: m, id: t.id, name: t.title, land: nil, theme: t).id("\(t.id) \(t.stamp)") }
                    }
                    Text(T.r("Add Picture")).font(.title2.bold()).padding(.top, 8)
                    LazyVGrid(columns: [GridItem(.adaptive(minimum: 220), spacing: 18)], spacing: 18) {
                        ForEach(m.themes.filter { !$0.ours }) { t in Card(m: m, id: t.id, name: t.name, land: nil, theme: t).id("\(t.id) \(t.stamp)") }
                        AddCard(m: m)
                    }
                }.padding(22)
            }
        }
        .ignoresSafeArea(edges: .top)
        .overlay(alignment: .topLeading) { Lights().ignoresSafeArea(edges: .top) }
        .safeAreaInset(edge: .bottom, spacing: 0) { VStack(spacing: 0) {
            if m.fresh != nil || m.updating != nil { UpdateBar(m: m); Divider() }
            HStack {
                Button { m.message = ""; m.picking = true } label: { Label(m.place.name, systemImage: "location.fill") }.buttonStyle(.plain).help(T.r("Change the city the sun follows"))
                    .popover(isPresented: $m.picking, arrowEdge: .top) { PlacePicker(m: m) }
                if !m.message.isEmpty, !m.picking { Text(m.message).foregroundColor(.orange).lineLimit(2) }
                Spacer()
                Toggle(T.r("Start at login"), isOn: Binding(get: { SMAppService.mainApp.status == .enabled }, set: { m.atLogin($0) })).toggleStyle(.checkbox).help(T.r("So the wallpaper follows the sun after a restart too"))
            }.font(.callout).padding(.horizontal, 22).padding(.vertical, 10).background(.bar)
        } }
        .frame(minWidth: 560, minHeight: 560)
        .onDrop(of: [.fileURL], isTargeted: nil) { m.dropped($0) }
        .sheet(item: $m.sheet) { SheetView(m: m, what: $0) }
        .id(m.config.language ?? "")                      // another language: every text again
    }
}

// MARK: - the app
func makeWindow(_ m: Model) -> NSWindow {
    let w = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 820, height: 860), styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView], backing: .buffered, defer: false)
    w.titlebarAppearsTransparent = true; w.titleVisibility = .hidden; w.isMovableByWindowBackground = false
    w.title = "Dayscape"; w.contentViewController = NSHostingController(rootView: Main(m: m)); w.setContentSize(NSSize(width: 820, height: 860))
    w.isReleasedWhenClosed = false; Near.win = w
    for b in [NSWindow.ButtonType.closeButton, .miniaturizeButton, .zoomButton] { w.standardWindowButton(b)?.isHidden = true }      // Lights stands in for them
    return w
}
final class Delegate: NSObject, NSApplicationDelegate, NSWindowDelegate, NSMenuDelegate {
    let m = Model()
    var win: NSWindow?, item: NSStatusItem!
    func applicationDidFinishLaunching(_ n: Notification) {
        item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        item.button?.image = NSImage(systemSymbolName: "sun.horizon", accessibilityDescription: "Dayscape"); item.button?.toolTip = "Dayscape"
        let menu = NSMenu(); menu.delegate = self; item.menu = menu
        let top = NSMenu(), a = NSMenuItem(), e = NSMenuItem(); top.addItem(a); top.addItem(e)      // so Cmd+Q, Cmd+W and Cmd+V work
        let am = NSMenu(); am.addItem(withTitle: T.r("Close"), action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w"); am.addItem(withTitle: T.r("Quit"), action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q"); a.submenu = am
        let em = NSMenu(title: T.r("Edit")); for (t, s, k) in [(T.r("Cut"), "cut:", "x"), (T.r("Copy"), "copy:", "c"), (T.r("Paste"), "paste:", "v"), (T.r("Select All"), "selectAll:", "a")] { em.addItem(withTitle: t, action: Selector((s)), keyEquivalent: k) }; e.submenu = em
        NSApp.mainMenu = top
        m.engine.update(); m.startWithMac(); item.isVisible = m.config.hideIcon != true
        m.changed = { [weak self] in self?.item.isVisible = self?.m.config.hideIcon != true }
        let login = NSAppleEventManager.shared().currentAppleEvent?.paramDescriptor(forKeyword: AEKeyword(keyAEPropData))?.enumCodeValue == keyAELaunchedAsLogInItem
        if !login || !m.config.on { open() }              // started with the Mac: stay out of the way
        DispatchQueue.main.asyncAfter(deadline: .now() + 10) { [weak self] in self?.m.renew() }
        Timer.scheduledTimer(withTimeInterval: 6 * 3600, repeats: true) { [weak self] _ in self?.m.renewAgain() }
    }
    func applicationShouldHandleReopen(_ s: NSApplication, hasVisibleWindows: Bool) -> Bool { open(); return true }
    func applicationShouldTerminateAfterLastWindowClosed(_ s: NSApplication) -> Bool { false }
    @objc func open() {
        if win == nil {
            m.mons = Mon.now(); m.screen = NSScreen.main?.key ?? ""
            m.preview = Engine.themeID(m.config, m.screen) ?? m.themes.first?.id; m.lookThere()
            let w = makeWindow(m)
            w.delegate = self; w.center(); win = w; m.ready(); m.look(); m.checkUpdate(false)
        }
        NSApp.setActivationPolicy(.regular); NSApp.activate(ignoringOtherApps: true); win?.makeKeyAndOrderFront(nil)
    }
    func applicationDidChangeScreenParameters(_ n: Notification) {      // a screen came or went
        m.stopPlay(); m.mons = Mon.now()
        if !m.mons.contains(where: { $0.key == m.screen }) { m.screen = NSScreen.main?.key ?? "" }
    }
    func windowWillClose(_ n: Notification) {             // the window and its pictures leave the memory
        m.stopPlay()
        DispatchQueue.main.async { self.win?.contentViewController = nil; self.win = nil; Pics.cache.removeAllObjects(); NSApp.setActivationPolicy(.accessory) }
    }
    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        let add = { (t: String, s: Selector?) in let i = NSMenuItem(title: t, action: s, keyEquivalent: ""); i.target = self; menu.addItem(i); return i }
        _ = add(T.r("Open Dayscape"), #selector(open)); menu.addItem(.separator())
        let on = m.config.on, h = m.config.held?.values.first, t = h.flatMap { h in m.themes.first { $0.id == h.theme } }
        add(T.r("Dynamic – follows the sun"), #selector(flip)).state = on && h == nil ? .on : .off
        add(T.r("Day"), #selector(day)).state = on && h != nil && h?.pic == t?.noonAndNight.0 ? .on : .off
        add(T.r("Night"), #selector(night)).state = on && h != nil && h?.pic == t?.noonAndNight.1 ? .on : .off
        menu.addItem(.separator())
        if on { _ = add(T.r("Turn off Dayscape"), #selector(off)) }
        _ = add(T.r("Quit"), #selector(quit))
    }
    @objc func flip() { if m.config.on { m.config.held = nil; m.automatic() } else { m.turn(true) } }
    @objc func day() { m.hold(day: true) }
    @objc func night() { m.hold(day: false) }
    @objc func off() { m.turn(false) }
    @objc func quit() { NSApp.terminate(nil) }
}

@main enum Start {
    static func main() {
        let a = CommandLine.arguments
        if a.count > 3, a[1] == "--moments" {             // for the tests: the same answers as on Linux?
            let t = Theme(id: "t", name: "t", entries: (try! JSONSerialization.jsonObject(with: Data(contentsOf: URL(fileURLWithPath: a[2]))) as! [String: Any])["entries"] as! [String], dir: Store.dir)
            for q in a[3...] {
                let f = q.split(separator: ",").map { Double($0)! }, day0 = Date(timeIntervalSince1970: f[0])
                print(t.moments(day0, f[1], f[2]).map { String(format: "%d:%.0f", $0.pic, $0.at) }.joined(separator: " "))
            }
            return
        }
        #if TEST
        if a.contains("--selftest") { selftest(); return }
        if a.contains("--proof") { proof(); return }
        if a.contains("--sun") { sunproof(); return }
        if a.contains("--moon") { moonproof(); return }
        if a.contains("--share") { shareproof(); return }
        if a.contains("--swap") { swap(); return }
        if a.contains("--browse") { browse(); return }
        if a.contains("--veil") { veil(); return }
        if a.contains("--lights") { lights(); return }
        if a.contains("--split") { split(); return }
        if a.contains("--gone") { gone(); return }
        if a.contains("--pull") { pullproof(); return }
        if a.contains("--start") { startproof(); return }
        if a.contains("--login") { loginproof(); return }
        if a.contains("--live") { liveproof(); return }
        if a.contains("--update") { var n = 0; Updater.install("0.1.99", { _ in n += 1 }) { e in print(e ?? "bytt, \(n) steg"); exit(0) }; RunLoop.main.run(); return }
        #endif
        let app = NSApplication.shared, d = Delegate()
        app.delegate = d; app.setActivationPolicy(.accessory); app.run()
        withExtendedLifetime(d) {}
    }
}
