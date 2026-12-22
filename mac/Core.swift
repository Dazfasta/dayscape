// Dayscape for macOS: the sun, the themes and which picture belongs to which moment. No windows in here.
import AppKit
import Foundation
import ImageIO

let VERSION = "0.1.8"

// MARK: - the sun (NOAA's formulas, good to about a minute)
enum Sun {
    static func altitude(_ t: Date, _ lat: Double, _ lon: Double) -> Double {
        var cal = Calendar(identifier: .gregorian); cal.timeZone = TimeZone(identifier: "UTC")!
        let c = cal.dateComponents([.hour, .minute, .second], from: t)
        let day = Double(cal.ordinality(of: .day, in: .year, for: t) ?? 1)
        let hour = Double(c.hour!) + Double(c.minute!) / 60 + Double(c.second!) / 3600
        let g = 2 * Double.pi / 365 * (day - 1 + (hour - 12) / 24)
        let a1 = 0.001868 * cos(g) - 0.032077 * sin(g)
        let a2 = -0.014615 * cos(2 * g) - 0.040849 * sin(2 * g)
        let eq = 229.18 * (0.000075 + a1 + a2)
        let d1 = 0.006918 - 0.399912 * cos(g) + 0.070257 * sin(g)
        let d2 = -0.006758 * cos(2 * g) + 0.000907 * sin(2 * g)
        let d3 = -0.002697 * cos(3 * g) + 0.00148 * sin(3 * g)
        let decl = d1 + d2 + d3
        let ha = ((hour * 60 + eq + 4 * lon) / 4 - 180) * .pi / 180, la = lat * .pi / 180
        let cz = max(-1, min(1, sin(la) * sin(decl) + cos(la) * cos(decl) * cos(ha)))
        return 90 - acos(cz) * 180 / .pi
    }
    /// Before noon by the sun: it stands in the east.
    static func morning(_ t: Date, _ lat: Double, _ lon: Double) -> Bool {
        altitude(t.addingTimeInterval(60), lat, lon) >= altitude(t, lat, lon)
    }
}

extension Sun {
    /// Sunrise and sunset in seconds after midnight; nil when the sun doesn't rise or set that day.
    static func times(_ day0: Date, _ lat: Double, _ lon: Double) -> (Double?, Double?) {
        var rise: Double?, set: Double?, prev = altitude(day0, lat, lon)
        for m in stride(from: 5.0, through: 1440, by: 5) {
            let a = altitude(day0.addingTimeInterval(m * 60), lat, lon)
            if prev < -0.833, a >= -0.833, rise == nil { rise = m * 60 }
            if prev >= -0.833, a < -0.833 { set = m * 60 }
            prev = a
        }
        return (rise, set)
    }
}

// MARK: - a theme
/// The entries say where in the day each picture belongs: n0–n1 the night, a-14…a0 dawn by the sun's height,
/// p0…p-14 dusk, d0:-1…1 / d1:-1…1 sunrise to sunset on a low winter sun or an ordinary one.
struct Theme: Identifiable, Equatable {
    let id: String, name: String, entries: [String], dir: URL
    /// Not Dayscape's own: "solar" [[the sun's height, its direction, picture]], "time" [[part of the day, picture]],
    /// "phases" [sunrise, day, sunset, night] with the pictures of each
    var kind = "light", plan: [[Double]] = [], count = 0, edition = 1, source = "", print = "", stamp = 0
    var light: Bool { kind == "light" }
    func image(_ i: Int) -> URL { dir.appendingPathComponent("img-\(i).jpg") }
    func small(_ i: Int) -> URL { dir.appendingPathComponent("small-\(i).jpg") }

    static func load(_ dir: URL) -> Theme? {
        let f = dir.appendingPathComponent("theme.json")
        guard let d = try? Data(contentsOf: f), let j = try? JSONSerialization.jsonObject(with: d) as? [String: Any],
              let name = j["name"] as? String, let kind = j["kind"] as? String else { return nil }
        var e: [String] = [], plan: [[Double]] = [], n = 0
        switch kind {
        case "light":
            e = j["entries"] as? [String] ?? []; n = e.count
            guard e.allSatisfy({ Theme.valid($0) }) else { return nil }
        case "solar", "time":
            plan = j["entries"] as? [[Double]] ?? []; n = Int((plan.compactMap { $0.last }.max() ?? -1)) + 1
            guard plan.allSatisfy({ $0.count == (kind == "solar" ? 3 : 2) && $0.last! >= 0 }) else { return nil }
        case "phases":
            let p = j["entries"] as? [String: [Double]] ?? [:]
            plan = ["sunrise", "day", "sunset", "night"].map { p[$0] ?? [] }; n = Int(plan.joined().max() ?? -1) + 1
            guard plan.joined().allSatisfy({ $0 >= 0 }) else { return nil }
        default: return nil
        }
        guard n > 0, n < 1000, (0..<n).allSatisfy({ FileManager.default.fileExists(atPath: dir.appendingPathComponent("img-\($0).jpg").path) }) else { return nil }
        let made = (try? f.resourceValues(forKeys: [.contentModificationDateKey]))?.contentModificationDate ?? Date()
        return Theme(id: dir.lastPathComponent, name: name, entries: e, dir: dir, kind: kind, plan: plan, count: n, edition: j["edition"] as? Int ?? 1,
                     source: j["source"] as? String ?? "", print: j["fp"] as? String ?? "", stamp: Int(made.timeIntervalSince1970))
    }
    static func valid(_ s: String) -> Bool {
        if s.hasPrefix("d0:") || s.hasPrefix("d1:") { return Double(s.dropFirst(3)) != nil }
        return "nap".contains(s.first ?? " ") && Double(s.dropFirst()) != nil
    }

    /// Which picture belongs to a moment, for themes that aren't Dayscape's own.
    private func pic(_ sec: Double, _ alt: Double, _ am: Bool, _ rise: Double?, _ set: Double?) -> Int {
        if kind == "solar" {                              // morning pictures before noon, evening ones after
            let half = plan.filter { ($0[1] < 180) == am }
            return Int((half.isEmpty ? plan : half).min { abs($0[0] - alt) < abs($1[0] - alt) }![2])
        }
        if kind == "time" {
            let f = sec / 86400
            return Int((plan.filter { $0[0] <= f }.max { $0[0] < $1[0] } ?? plan.max { $0[0] < $1[0] }!)[1])
        }
        let day = plan[1].isEmpty ? plan[3] : plan[1], night = plan[3].isEmpty ? plan[1] : plan[3], any = Int(plan.joined().first ?? 0)
        guard let r = rise, let s = set else { return Int((alt > 0 ? day : night).first ?? Double(any)) }
        let H = 3600.0, spans = [(0, r - H, r + H), (1, r + H, s - H), (2, s - H, s + H), (3, s + H, r - H + 86400)]
        for (k, a, b) in spans where !plan[k].isEmpty {
            let x = k == 3 && sec < a ? sec + 86400 : sec
            if a <= x, x < b { return Int(plan[k][min(plan[k].count - 1, Int((x - a) / max(1, b - a) * Double(plan[k].count)))]) }
        }
        return Int(night.first ?? Double(any))
    }
    /// The same for the whole day: [(when a picture takes over, picture)]
    private func switches(_ day0: Date, _ lat: Double, _ lon: Double) -> [(at: Double, pic: Int)] {
        let (rise, set) = Sun.times(day0, lat, lon)
        var out: [(at: Double, pic: Int)] = []
        for m in stride(from: 0.0, to: 1440, by: 2) {
            let t = day0.addingTimeInterval(m * 60), p = pic(m * 60, Sun.altitude(t, lat, lon), Sun.morning(t, lat, lon), rise, set)
            if out.last?.pic != p { out.append((m * 60, p)) }
        }
        let all = out                                     // under six minutes is only wavering around a switch
        out = all.enumerated().filter { i, s in i == 0 || (i + 1 < all.count ? all[i + 1].at : 86400) - s.at >= 360 }.map { $0.element }
        out = out.reduce(into: []) { r, s in if r.last?.pic != s.pic { r.append(s) } }
        if out.count > 1, out[0].pic == out.last!.pic { out.removeFirst() }     // the same one across midnight
        return out
    }
    /// [(second of the day, picture)]: when each picture is exactly right at this place today, in order.
    /// (Other people's themes and your own: when it takes over.)
    func moments(_ day0: Date, _ lat: Double, _ lon: Double) -> [(at: Double, pic: Int)] {
        if !light { return switches(day0, lat, lon) }
        let step = 4.0
        let alt = (0..<360).map { Sun.altitude(day0.addingTimeInterval(Double($0) * step * 60), lat, lon) }
        let n = alt.count, top = alt.max()!, low = alt.min()!
        let noon = alt.firstIndex(of: top)!, mid = alt.firstIndex(of: low)!
        let wrap = { (x: Double) -> Double in let r = x.truncatingRemainder(dividingBy: 86400); return r < 0 ? r + 86400 : r }
        let dawn: (Double) -> Double, dusk: (Double) -> Double
        if top - low < 2 {                       // at the poles the sun only circles: use the clock
            dawn = { 6 * 3600 + $0 * 400 }; dusk = { 18 * 3600 - $0 * 400 }
        } else {
            // a sun that never rises, or never sets, still gets its short day or night
            let zero = top < 1 ? top - min(1, (top - low) * 0.15) : low > -3 ? low + min(3, (top - low) * 0.3) : -0.833
            let k = min(1, (zero - low) / 17)    // bright summer nights: a shorter twilight
            let cross = { (h0: Double, up: Bool) -> Double in
                let h = zero + h0 * k, a = up ? mid : noon, steps = ((up ? noon - mid : mid - noon) + n) % n
                for i in 0..<steps {
                    let y0 = alt[(a + i) % n], y1 = alt[(a + i + 1) % n]
                    if up ? (y0 < h && h <= y1) : (y0 >= h && h > y1) {
                        return wrap((Double(a + i) + (h - y0) / (y1 - y0)) * step * 60)
                    }
                }
                return Double(up ? noon : mid) * step * 60
            }
            dawn = { cross($0, true) }; dusk = { cross($0, false) }
        }
        let rise = dawn(0), set = dusk(0), day = wrap(set - rise), evening = dusk(-14), night = wrap(dawn(-14) - dusk(-14))
        let track = top < 18 ? "d0:" : "d1:"
        var out: [(at: Double, pic: Int)] = []
        for (i, p) in entries.enumerated() {
            let t: Double
            switch p.first! {
            case "n": t = evening + Double(p.dropFirst())! * night
            case "a": t = dawn(Double(p.dropFirst())!)
            case "p": t = dusk(Double(p.dropFirst())!)
            default:
                guard p.hasPrefix(track) else { continue }
                t = rise + (Double(p.dropFirst(3))! + 1) / 2 * day
            }
            out.append((wrap(t), i))
        }
        return out.sorted { ($0.at, $0.pic) < ($1.at, $1.pic) }
    }

    /// The picture whose moment is nearest, and how many seconds until another one takes over.
    static func pick(_ ms: [(at: Double, pic: Int)], _ sec: Double) -> (pic: Int, left: Double) {
        guard ms.count > 1 else { return (ms.first?.pic ?? 0, 3600) }
        let gap = { (a: Double, b: Double) -> Double in b >= a ? b - a : b - a + 86400 }
        let k = ms.firstIndex { $0.at > sec } ?? ms.count
        let a = ms[(k - 1 + ms.count) % ms.count], b = ms[k % ms.count], c = ms[(k + 1) % ms.count]
        let since = gap(a.at, sec), until = gap(sec, b.at)
        return since <= until ? (a.pic, (until - since) / 2) : (b.pic, until + gap(b.at, c.at) / 2)
    }
    /// The picture at a time, the one it is turning into, how far that has come, and how long the whole fade takes.
    func blend(_ ms: [(at: Double, pic: Int)], _ sec: Double, _ slow: Double) -> (a: Int, b: Int, f: Double, long: Double) {
        guard ms.count > 1 else { let p = ms.first?.pic ?? 0; return (p, p, 0, 0) }
        let gap = { (a: Double, b: Double) -> Double in b >= a ? b - a : b - a + 86400 }, n = ms.count
        let k = (ms.lastIndex { $0.at <= sec } ?? n - 1), a = ms[k], b = ms[(k + 1) % n]
        if light {                                        // always on its way to the next
            if slow < 3600 { let p = Theme.pick(ms, sec).pic; return (p, p, 0, 0) }
            let long = gap(a.at, b.at); return (a.pic, b.pic, long > 0 ? min(1, gap(a.at, sec) / long) : 0, long)
        }
        for i in [k, (k + 1) % n] {                       // a fade lies around the moment one picture takes over
            let p = ms[(i - 1 + n) % n], q = ms[i], r = ms[(i + 1) % n]
            let T = min(slow > 3 && !Light.same(small(p.pic), small(q.pic)) ? 0 : slow, gap(p.at, q.at) / 2, n == 2 ? 86400 : gap(q.at, r.at) / 2)
            if T < 10 { continue }
            let since = gap(q.at, sec), until = gap(sec, q.at)
            if i == k, since < T / 2 { return (p.pic, q.pic, 0.5 + since / T, T) }
            if i != k || n == 2, until < T / 2 { return (p.pic, q.pic, 0.5 - until / T, T) }
        }
        return (a.pic, a.pic, 0, 0)
    }
    /// A few pictures that tell the whole day: [(second it is on, picture)]
    func keys(_ ms: [(at: Double, pic: Int)]) -> [(at: Double, pic: Int)] {
        if !light {                                       // each picture once, at most nine
            var seen = Set<Int>(); let one = ms.filter { seen.insert($0.pic).inserted }
            return one.count <= 9 ? one : (0..<9).map { one[$0 * one.count / 9] }
        }
        let spots: [(String, Double)] = [("n", 1), ("a", -5), ("a", 0), ("d", -0.6), ("d", 0), ("d", 0.5), ("p", 0), ("p", -4.5), ("n", 0)]
        var out: [(at: Double, pic: Int)] = []
        for (kind, v) in spots {
            let val = { (i: Int) -> Double in Double(self.entries[i].dropFirst(kind == "d" ? 3 : 1)) ?? 99 }
            if let hit = ms.filter({ entries[$0.pic].hasPrefix(kind) }).min(by: { abs(val($0.pic) - v) < abs(val($1.pic) - v) }), !out.contains(where: { $0.pic == hit.pic }) { out.append(hit) }
        }
        return out.sorted { $0.at < $1.at }
    }
    /// The picture in the middle of the day, and the one in the middle of the night.
    var noonAndNight: (Int, Int) {
        switch kind {
        case "solar": return (Int(plan.max { $0[0] < $1[0] }![2]), Int(plan.min { $0[0] < $1[0] }![2]))
        case "time": return (Int(plan.min { abs($0[0] - 0.5) < abs($1[0] - 0.5) }![1]), Int(plan.min { min($0[0], 1 - $0[0]) < min($1[0], 1 - $1[0]) }![1]))
        case "phases": let d = plan[1].isEmpty ? plan.joined().map { $0 } : plan[1], n = plan[3].isEmpty ? plan.joined().map { $0 } : plan[3]; return (Int(d[d.count / 2]), Int(n[n.count / 2]))
        default: break
        }
        let near = { (pre: String, v: Double) in
            self.entries.enumerated().filter { $0.element.hasPrefix(pre) }
                .min { abs(Double($0.element.dropFirst(pre.count))! - v) < abs(Double($1.element.dropFirst(pre.count))! - v) }?.offset ?? 0 }
        return (near("d1:", 0), near("n", 0.5))
    }
}

/// Do two pictures have their shadows in the same places? If not, a slow fade would show both at once.
enum Light {
    private static var known: [String: Bool] = [:], edges: [String: [Float]] = [:], lock = NSLock()
    static func same(_ a: URL, _ b: URL) -> Bool {
        if a == b { return true }
        lock.lock(); defer { lock.unlock() }
        let k = a.path + "|" + b.path; if let v = known[k] { return v }
        guard let x = edge(a), let y = edge(b) else { return true }
        let v = zip(x, y).reduce(Float(0)) { $0 + $1.0 * $1.1 } >= 0.72; known[k] = v; return v
    }
    static func forget() { lock.lock(); known = [:]; edges = [:]; lock.unlock() }
    /// Where a picture has edges, as 160×90 numbers with mean 0 and length 1. Colour and brightness don't matter.
    private static func edge(_ u: URL) -> [Float]? {
        if let e = edges[u.path] { return e }
        let W = 160, H = 90; var g = [UInt8](repeating: 0, count: W * H)
        guard let s = CGImageSourceCreateWithURL(u as CFURL, nil), let im = CGImageSourceCreateThumbnailAtIndex(s, 0, [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceThumbnailMaxPixelSize: 320] as CFDictionary),
              let c = CGContext(data: &g, width: W, height: H, bitsPerComponent: 8, bytesPerRow: W, space: CGColorSpaceCreateDeviceGray(), bitmapInfo: 0) else { return nil }
        c.interpolationQuality = .medium; c.draw(im, in: CGRect(x: 0, y: 0, width: W, height: H))
        var e: [Float] = []
        for y in 1..<H { for x in 1..<W { let i = y * W + x, v = Float(g[i]); let p = v - Float(g[i - W]), q = v - Float(g[i - 1]); e.append((p * p + q * q).squareRoot()) } }
        let m = e.reduce(0, +) / Float(e.count), l = max(1e-6, e.reduce(0) { $0 + ($1 - m) * ($1 - m) }.squareRoot())
        e = e.map { ($0 - m) / l }; edges[u.path] = e; return e
    }
}

// MARK: - Dayscape's own landscapes, fetched when you pick one
struct Landscape: Identifiable {
    let name: String, mb: Int, key: String
    var id: String { "dayscape-" + key }
    static let from = "v0.1.7", edition = 1              // a higher number: those with older pictures are offered the new ones
    static let all = [Landscape(name: "Oasis", mb: 336, key: "oasis"), Landscape(name: "Fjord", mb: 213, key: "fjord"),
                      Landscape(name: "Canyon", mb: 235, key: "canyon"), Landscape(name: "Winter Lake", mb: 418, key: "winter-lake"),
                      Landscape(name: "Fuji", mb: 413, key: "fuji"), Landscape(name: "Pyramids", mb: 173, key: "pyramids")]
    var zip: URL { URL(string: "https://github.com/Dazfasta/dayscape/releases/download/\(Self.from)/theme-\(key).zip")! }
    func thumb(_ part: String) -> URL { URL(string: "https://raw.githubusercontent.com/Dazfasta/dayscape/\(Self.from)/themes/\(key)-\(part).jpg")! }
}

// MARK: - what you have chosen, kept in one small file
struct Place: Codable, Equatable { var name: String, lat: Double, lon: Double }
struct Held: Codable, Equatable { var theme: String, pic: Int }
struct Config: Codable {
    var on = false
    var theme: String?                    // every screen …
    var screens: [String: String] = [:]   // … unless a screen has its own
    var same = true
    var held: [String: Held]?             // screen (* = every one) -> the picture you stopped at
    var alone: [String]?                  // screens Dayscape never touches
    var place: Place?
    var before: [String: String] = [:]    // the wallpapers you had, so Off can put them back
    // everything below may be missing in the file from an older version
    var fade: Int?                        // seconds one picture takes to turn into the next (nothing = an hour)
    var shuffle: Bool?, day: Int?         // another landscape every day, and the day the last one was picked
    var size: Int?                        // height of the pictures made (nothing = the screen's own, -1 = as big as they come)
    var dark: Bool?, wasDark: Bool?       // the Mac turns dark at sunset
    var style: String?, language: String?, hideIcon: Bool?
    var slow: Double { Double(fade ?? 3600) }
}

enum Store {
    static let dir: URL = {
        if let d = ProcessInfo.processInfo.environment["DAYSCAPE_HOME"] { return URL(fileURLWithPath: d) }
        return FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("Dayscape")
    }()
    static let themes = dir.appendingPathComponent("themes"), file = dir.appendingPathComponent("config.json")

    static func load() -> Config {
        (try? Data(contentsOf: file)).flatMap { try? JSONDecoder().decode(Config.self, from: $0) } ?? Config()
    }
    static func save(_ c: Config) {
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        let e = JSONEncoder(); e.outputFormatting = [.prettyPrinted, .sortedKeys]
        try? e.encode(c).write(to: file, options: .atomic)
    }
    static func allThemes() -> [Theme] {
        let d = (try? FileManager.default.contentsOfDirectory(at: themes, includingPropertiesForKeys: nil, options: .skipsHiddenFiles)) ?? []
        return d.compactMap(Theme.load).sorted { $0.name < $1.name }
    }
    static func slug(_ name: String) -> URL {
        let b = String(name.lowercased().map { $0.isASCII && ($0.isLetter || $0.isNumber) ? $0 : "-" }).split(separator: "-").joined(separator: "-")
        var u = themes.appendingPathComponent(b.isEmpty ? "theme" : b), n = 2
        while FileManager.default.fileExists(atPath: u.path) { u = themes.appendingPathComponent("\(b.isEmpty ? "theme" : b)-\(n)"); n += 1 }
        return u
    }
    static func bytes() -> Int {
        var n = 0
        for case let u as URL in FileManager.default.enumerator(at: dir, includingPropertiesForKeys: [.fileSizeKey]) ?? .init() { n += (try? u.resourceValues(forKeys: [.fileSizeKey]))?.fileSize ?? 0 }
        return n
    }
    /// The city your clock is set to – right enough to start with, without asking for your location.
    static func guess() -> Place {
        let id = TimeZone.current.identifier
        let name = id.split(separator: "/").last.map { $0.replacingOccurrences(of: "_", with: " ") } ?? id
        for line in ((try? String(contentsOfFile: "/usr/share/zoneinfo/zone.tab", encoding: .utf8)) ?? "").split(separator: "\n") {
            let f = line.split(separator: "\t")
            if f.count >= 3, f[2] == id, let (la, lo) = coord(String(f[1])) { return Place(name: name, lat: la, lon: lo) }
        }
        return Place(name: "Greenwich", lat: 51.48, lon: 0)
    }
    static func coord(_ s: String) -> (Double, Double)? {        // +5920+01803 or +405122-0735938
        guard let cut = s.dropFirst().lastIndex(where: { $0 == "+" || $0 == "-" }) else { return nil }
        let one = { (p: Substring, deg: Int) -> Double? in
            let d = p.dropFirst(); guard d.count >= deg + 2, let a = Double(d.prefix(deg)), let b = Double(d.dropFirst(deg).prefix(2)) else { return nil }
            let c = Double(d.dropFirst(deg + 2)) ?? 0
            return (p.first == "-" ? -1 : 1) * (a + b / 60 + c / 3600)
        }
        guard let la = one(s[s.startIndex..<cut], 2), let lo = one(s[cut...], 3) else { return nil }
        return (la, lo)
    }
}

// MARK: - fetching a landscape
final class Fetch: NSObject, URLSessionDownloadDelegate {
    private let item: Landscape, progress: (Double) -> Void, done: (String?) -> Void
    private var session: URLSession!, finished = false
    init(_ item: Landscape, progress: @escaping (Double) -> Void, done: @escaping (String?) -> Void) {
        self.item = item; self.progress = progress; self.done = done
        super.init()
        session = URLSession(configuration: .ephemeral, delegate: self, delegateQueue: nil)
        session.downloadTask(with: item.zip).resume()
    }
    func cancel() { session.invalidateAndCancel() }
    private func end(_ error: String?) {
        if finished { return }; finished = true
        session.finishTasksAndInvalidate(); DispatchQueue.main.async { self.done(error) }
    }
    func urlSession(_ s: URLSession, downloadTask: URLSessionDownloadTask, didWriteData: Int64, totalBytesWritten got: Int64, totalBytesExpectedToWrite all: Int64) {
        let f = Double(got) / Double(all > 0 ? all : Int64(item.mb) * 1_000_000)
        DispatchQueue.main.async { self.progress(min(0.92, 0.92 * f)) }
    }
    func urlSession(_ s: URLSession, downloadTask: URLSessionDownloadTask, didFinishDownloadingTo zip: URL) {
        let fm = FileManager.default, tmp = Store.themes.appendingPathComponent(".get-" + UUID().uuidString)
        defer { try? fm.removeItem(at: tmp) }
        do {
            guard (downloadTask.response as? HTTPURLResponse)?.statusCode == 200 else { throw CocoaError(.fileReadUnknown) }
            try fm.createDirectory(at: tmp, withIntermediateDirectories: true)
            let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/bin/unzip")
            p.arguments = ["-qq", "-o", "-j", zip.path, "theme.json", "img-*.jpg", "small-*.jpg", "-d", tmp.path]   // only a theme's own files
            try p.run(); p.waitUntilExit()
            guard p.terminationStatus == 0, Theme.load(tmp) != nil else { throw CocoaError(.fileReadCorruptFile) }
            let home = Store.themes.appendingPathComponent(item.id)
            if fm.fileExists(atPath: home.path) { _ = try fm.replaceItemAt(home, withItemAt: tmp) } else { try fm.moveItem(at: tmp, to: home) }
            end(nil)
        } catch { end(T.r("Couldn't save the pictures. Is there enough space on the disk?")) }
    }
    func urlSession(_ s: URLSession, task: URLSessionTask, didCompleteWithError error: Error?) {
        if let e = error { end((e as? URLError)?.code == .cancelled ? "" : T.r("Couldn't download. Check your internet connection and try again.")) }
    }
}

// MARK: - a picture in exactly the screen's size, so no Mac has to carry 8K around
enum Fit {
    static let dir = Store.dir.appendingPathComponent("now")
    static func make(_ src: URL, _ dst: URL, _ px: CGSize) -> Bool {
        let fm = FileManager.default
        if fm.fileExists(atPath: dst.path) { return true }
        try? fm.createDirectory(at: dir, withIntermediateDirectories: true)
        return autoreleasepool {
            guard px.width > 0, px.height > 0, let s = CGImageSourceCreateWithURL(src as CFURL, [kCGImageSourceShouldCache: false] as CFDictionary),
                  let p = CGImageSourceCopyPropertiesAtIndex(s, 0, nil) as? [CFString: Any],
                  let w = p[kCGImagePropertyPixelWidth] as? Double, let h = p[kCGImagePropertyPixelHeight] as? Double else { return false }
            let k = max(px.width / w, px.height / h)                     // fills the screen, the rest is cut away evenly
            let o: [CFString: Any] = [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceShouldCache: false,
                                      kCGImageSourceThumbnailMaxPixelSize: Int(ceil(max(w, h) * min(1, k)))]
            guard let im = CGImageSourceCreateThumbnailAtIndex(s, 0, o as CFDictionary) else { return false }
            let iw = CGFloat(im.width), ih = CGFloat(im.height), f = min(1, min(iw / px.width, ih / px.height))
            let cw = min(iw, px.width * f), ch = min(ih, px.height * f)
            guard let cut = im.cropping(to: CGRect(x: ((iw - cw) / 2).rounded(), y: ((ih - ch) / 2).rounded(), width: cw.rounded(), height: ch.rounded())) else { return false }
            return jpg(cut, dst, 0.93)
        }
    }
    static func jpg(_ im: CGImage, _ dst: URL, _ quality: Double) -> Bool {
        let part = dst.appendingPathExtension("part")
        guard let d = CGImageDestinationCreateWithURL(part as CFURL, "public.jpeg" as CFString, 1, nil) else { return false }
        CGImageDestinationAddImage(d, im, [kCGImageDestinationLossyCompressionQuality: quality] as CFDictionary)
        return CGImageDestinationFinalize(d) && (try? FileManager.default.moveItem(at: part, to: dst)) != nil
    }
    /// Part of the way from one finished picture to the next.
    static func mix(_ a: URL, _ b: URL, _ f: Double, _ dst: URL) -> Bool {
        if FileManager.default.fileExists(atPath: dst.path) { return true }
        return autoreleasepool {
            let open = { (u: URL) -> CGImage? in CGImageSourceCreateWithURL(u as CFURL, nil).flatMap { CGImageSourceCreateImageAtIndex($0, 0, [kCGImageSourceShouldCache: false] as CFDictionary) } }
            guard let x = open(a), let y = open(b), let c = CGContext(data: nil, width: x.width, height: x.height, bitsPerComponent: 8, bytesPerRow: 0,
                  space: x.colorSpace?.model == .rgb ? x.colorSpace! : CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else { return false }
            let r = CGRect(x: 0, y: 0, width: x.width, height: x.height)
            c.draw(x, in: r); c.setAlpha(f); c.draw(y, in: r)
            return c.makeImage().map { jpg($0, dst, 0.93) } ?? false
        }
    }
    static func clean(_ keep: Set<String>) {
        for f in (try? FileManager.default.contentsOfDirectory(atPath: dir.path)) ?? [] where !keep.contains(f) {
            try? FileManager.default.removeItem(at: dir.appendingPathComponent(f))
        }
    }
}

// MARK: - the wallpaper itself
extension NSScreen {
    /// The same after a restart and in another port, unlike the display number.
    var key: String {
        let id = deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? CGDirectDisplayID ?? 0
        guard let u = CGDisplayCreateUUIDFromDisplayID(id)?.takeRetainedValue() else { return "\(id)" }
        return CFUUIDCreateString(nil, u) as String
    }
}

/// macOS swaps wallpapers in a blink. So the new picture first fades in on a thin window between the wallpaper and the
/// icons; then the real wallpaper is changed underneath and the window is gone. The graphics card does the work.
enum Veil {
    static var on: [String: (win: NSWindow, url: URL)] = [:]
    static let time = 0.9
    static func open(_ u: URL) -> CGImage? {
        CGImageSourceCreateWithURL(u as CFURL, nil).flatMap { CGImageSourceCreateImageAtIndex($0, 0, [kCGImageSourceShouldCacheImmediately: true] as CFDictionary) }
    }
    static func off(_ key: String) { on.removeValue(forKey: key)?.win.orderOut(nil) }
    static func show(_ url: URL, _ im: CGImage?, _ s: NSScreen, _ change: @escaping () -> Void) {
        guard let im = im else { return change() }
        let key = s.key, w = NSWindow(contentRect: s.frame, styleMask: .borderless, backing: .buffered, defer: false), old = on[key]?.win
        w.level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopWindow)) + 1)
        w.collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]; w.ignoresMouseEvents = true; w.isOpaque = false; w.backgroundColor = .clear
        w.hasShadow = false; w.isReleasedWhenClosed = false; w.animationBehavior = .none; w.isExcludedFromWindowsMenu = true
        let v = NSView(frame: NSRect(origin: .zero, size: s.frame.size)), l = CALayer(); v.layer = l; v.wantsLayer = true
        l.contents = im; l.contentsGravity = .resizeAspectFill; l.opacity = 0
        w.contentView = v; w.setFrame(s.frame, display: true); w.orderFront(nil); on[key] = (w, url)
        CATransaction.begin()
        CATransaction.setCompletionBlock {
            old?.orderOut(nil)
            guard on[key]?.win === w else { return }      // you have chosen another one meanwhile
            change()
            DispatchQueue.main.asyncAfter(deadline: .now() + 2.5) { if on[key]?.win === w { off(key) } }      // macOS needs a moment to open it
        }
        let a = CABasicAnimation(keyPath: "opacity"); a.fromValue = 0; a.toValue = 1; a.duration = time; a.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut)
        l.opacity = 1; l.add(a, forKey: "in")
        CATransaction.commit()
    }
}

/// Changes the wallpaper and then sleeps until the next picture is due. Nothing runs in between.
final class Engine {
    var config: () -> Config, theme: (String) -> Theme?, remember: ([String: String]) -> Void
    var newDay: (Int) -> Void = { _ in }, night: (Bool) -> Void = { _ in }      // pick today's landscape; the sun went down or up
    private var timer: Timer?
    private let work = DispatchQueue(label: "dayscape.fit", qos: .utility)
    private var shown: [String: URL] = [:]                // screen -> the picture it has now
    private var parts: [String: [URL]] = [:]              // … and the files it is made of
    init(config: @escaping () -> Config, theme: @escaping (String) -> Theme?, remember: @escaping ([String: String]) -> Void) {
        self.config = config; self.theme = theme; self.remember = remember
        let ws = NSWorkspace.shared.notificationCenter, nc = NotificationCenter.default
        // macOS keeps one wallpaper per desktop (Space), so a desktop you switch to gets the right picture too
        for n in [NSWorkspace.didWakeNotification, NSWorkspace.screensDidWakeNotification, NSWorkspace.activeSpaceDidChangeNotification] {
            ws.addObserver(forName: n, object: nil, queue: .main) { [weak self] _ in self?.update() }
        }
        for n in [NSApplication.didChangeScreenParametersNotification, .NSSystemClockDidChange, .NSSystemTimeZoneDidChange] {
            nc.addObserver(forName: n, object: nil, queue: .main) { [weak self] _ in self?.update() }
        }
    }
    static func themeID(_ c: Config, _ screen: String) -> String? { c.same ? c.theme : c.screens[screen] ?? c.theme }

    /// What a landscape shows at a time: one picture, or some steps on the way to the next one.
    struct Look: Equatable { var a: Int, b: Int, step: Int, of: Int }
    static func look(_ t: Theme, _ ms: [(at: Double, pic: Int)], _ sec: Double, _ slow: Double) -> Look {
        let q = t.blend(ms, sec, slow), n = q.long <= 0 ? 1 : t.light ? 4 : max(4, Int(q.long / (slow >= 3600 ? 120 : 60))), k = Int((q.f * Double(n)).rounded())
        return k == 0 ? Look(a: q.a, b: q.a, step: 0, of: 1) : k >= n ? Look(a: q.b, b: q.b, step: 0, of: 1) : Look(a: q.a, b: q.b, step: k, of: n)
    }
    /// The look now, and how many seconds until it changes (an hour at most).
    static func lookNow(_ t: Theme, _ ms: [(at: Double, pic: Int)], _ sec: Double, _ slow: Double) -> (look: Look, left: Double) {
        let now = look(t, ms, sec, slow)
        for d in stride(from: 10.0, to: 3600, by: 10) where look(t, ms, (sec + d).truncatingRemainder(dividingBy: 86400), slow) != now { return (now, d) }
        return (now, 3600)
    }

    func update() {
        timer?.invalidate(); timer = nil
        let now = Date(), day0 = Calendar.current.startOfDay(for: now), sec = now.timeIntervalSince(day0)
        if config().on, config().shuffle == true, let d = Calendar.current.ordinality(of: .day, in: .era, for: now), config().day != d { newDay(d) }
        let c = config(); guard c.on, let place = c.place else { return }
        var next = 3600.0, before = c.before, cache: [String: (look: Look, left: Double)] = [:]
        next = min(next, max(1, (Calendar.current.date(byAdding: .day, value: 1, to: day0) ?? now).timeIntervalSince(now)))
        if c.dark == true {
            let (rise, set) = Sun.times(day0, place.lat, place.lon)
            let down = rise != nil && set != nil ? (rise! < set! ? sec < rise! || sec >= set! : sec >= set! && sec < rise!) : Sun.altitude(now, place.lat, place.lon) < -0.833
            night(down)
            for x in [rise, set] { if let x = x, x > sec { next = min(next, x - sec) } }
        }
        for s in NSScreen.screens {
            if (c.alone ?? []).contains(s.key) { giveBack(c, s); continue }
            guard let id = Self.themeID(c, s.key), let t = theme(id) else { continue }
            let hit: (look: Look, left: Double)
            if let h = (c.held ?? [:])[c.same ? "*" : s.key], h.theme == id, (0..<t.count).contains(h.pic) { hit = (Look(a: h.pic, b: h.pic, step: 0, of: 1), 3600) }
            else { hit = cache[id] ?? Self.lookNow(t, t.moments(day0, place.lat, place.lon), sec, c.slow); cache[id] = hit }
            let have = NSWorkspace.shared.desktopImageURL(for: s)
            if let h = have, before[s.key] == nil, !h.path.hasPrefix(Store.dir.path) { before[s.key] = h.path }
            var px = s.convertRectToBacking(NSRect(origin: .zero, size: s.frame.size)).size
            if let h = c.size, h != 0, px.height > 0 { let k = h < 0 ? 8 : CGFloat(h) / px.height; px = CGSize(width: (px.width * k).rounded(), height: (px.height * k).rounded()) }
            let l = hit.look, tail = "\(Int(px.width))x\(Int(px.height)).jpg", name = { (p: Int) in "\(t.id)-\(t.stamp)-\(p)-\(tail)" }
            let a = Fit.dir.appendingPathComponent(name(l.a)), b = Fit.dir.appendingPathComponent(name(l.b))
            let url = l.step == 0 ? a : Fit.dir.appendingPathComponent("\(t.id)-\(t.stamp)-\(l.a)-\(l.b)-\(l.step)of\(l.of)-\(tail)"), key = s.key
            shown[key] = url; parts[key] = [a, b, url]
            if have != url, Veil.on[key]?.url != url {
                work.async { [weak self] in
                    guard Fit.make(t.image(l.a), a, px), l.step == 0 || (Fit.make(t.image(l.b), b, px) && Fit.mix(a, b, Double(l.step) / Double(l.of), url)) else { return }
                    let im = Veil.open(url)
                    DispatchQueue.main.async {
                        let ok = { [weak self] () -> NSScreen? in
                            guard let self = self, self.shown[key] == url, self.config().on, !(self.config().alone ?? []).contains(key) else { return nil }
                            return NSScreen.screens.first { $0.key == key }
                        }
                        guard let s = ok() else { return }
                        Veil.show(url, im, s) {
                            if let s = ok() { try? NSWorkspace.shared.setDesktopImageURL(url, for: s, options: [.imageScaling: NSImageScaling.scaleProportionallyUpOrDown.rawValue, .allowClipping: true]) }
                        }
                    }
                }
            }
            next = min(next, hit.left)
        }
        if before != c.before { remember(before) }
        let keep = Set(parts.values.joined().map { $0.lastPathComponent })
        DispatchQueue.main.asyncAfter(deadline: .now() + 60) { [weak self] in      // the picture before may still be fading out
            guard let self = self, Set(self.parts.values.joined().map { $0.lastPathComponent }) == keep else { return }
            self.work.async { Fit.clean(keep) }
        }
        let t = Timer(timeInterval: max(5, next + 1), repeats: false) { [weak self] _ in self?.update() }
        t.tolerance = 10                                  // lets the Mac bundle it with other wake-ups
        RunLoop.main.add(t, forMode: .common); timer = t
    }
    /// A screen left alone gets the wallpaper it had, if Dayscape's is still on it.
    private func giveBack(_ c: Config, _ s: NSScreen) {
        shown[s.key] = nil; parts[s.key] = nil; Veil.off(s.key)
        guard let h = NSWorkspace.shared.desktopImageURL(for: s), h.path.hasPrefix(Store.dir.path),
              let p = c.before[s.key], FileManager.default.fileExists(atPath: p) else { return }
        try? NSWorkspace.shared.setDesktopImageURL(URL(fileURLWithPath: p), for: s, options: [:])
    }
    func putBack(_ c: Config) {
        timer?.invalidate(); timer = nil; shown = [:]; parts = [:]
        for s in NSScreen.screens where !(c.alone ?? []).contains(s.key) {
            if let p = c.before[s.key], FileManager.default.fileExists(atPath: p) { try? NSWorkspace.shared.setDesktopImageURL(URL(fileURLWithPath: p), for: s, options: [:]) }
        }
    }
}
