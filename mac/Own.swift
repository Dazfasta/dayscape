// Dayscape for macOS: your own pictures. A file from macOS (.heic), a theme file (.ddw), several photos, or one photo made into a whole day.
import AppKit
import CoreImage
import CryptoKit
import ImageIO

struct Oops: LocalizedError { let m: String; init(_ m: String) { self.m = m }; var errorDescription: String? { m } }

enum Own {
    static let types = ["jpg", "jpeg", "png", "webp", "heic", "heif", "avif", "tif", "tiff"]

    /// Same file, same print, even if it has been renamed or moved.
    static func print(_ u: URL) -> String {
        guard let f = try? FileHandle(forReadingFrom: u), let d = try? f.read(upToCount: 1 << 20) else { return "" }
        let size = (try? u.resourceValues(forKeys: [.fileSizeKey]))?.fileSize ?? 0
        return "\(size)-" + Insecure.SHA1.hash(data: d).map { String(format: "%02x", $0) }.joined().prefix(16)
    }
    /// A picture the right way up, at most 8K.
    static func open(_ u: URL, _ side: Int = 7680) -> CGImage? {
        guard let s = CGImageSourceCreateWithURL(u as CFURL, [kCGImageSourceShouldCache: false] as CFDictionary) else { return nil }
        return CGImageSourceCreateThumbnailAtIndex(s, CGImageSourceGetPrimaryImageIndex(s), [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceCreateThumbnailWithTransform: true,
                                                                                                kCGImageSourceShouldCache: false, kCGImageSourceThumbnailMaxPixelSize: side] as CFDictionary)
    }
    private static func put(_ im: CGImage, _ dir: URL, _ i: Int) throws {
        let big = dir.appendingPathComponent("img-\(i).jpg")
        guard Fit.jpg(im, big, 0.95), let s = open(big, 1280), Fit.jpg(s, dir.appendingPathComponent("small-\(i).jpg"), 0.88) else { throw Oops(T.r("Couldn't save the pictures. Is there enough space on the disk?")) }
    }
    /// Made in a hidden folder and moved in place when everything is there.
    private static func build(_ name: String, _ kind: String, _ source: String, _ fp: String, _ work: (URL) throws -> Any) throws -> String {
        let fm = FileManager.default, tmp = Store.themes.appendingPathComponent(".add-" + UUID().uuidString)
        defer { try? fm.removeItem(at: tmp) }
        try fm.createDirectory(at: tmp, withIntermediateDirectories: true)
        let entries = try work(tmp)
        let j: [String: Any] = ["name": name, "kind": kind, "entries": entries, "source": source, "fp": fp, "count": (try fm.contentsOfDirectory(atPath: tmp.path)).filter { $0.hasPrefix("img-") }.count]
        try JSONSerialization.data(withJSONObject: j, options: .prettyPrinted).write(to: tmp.appendingPathComponent("theme.json"))
        guard Theme.load(tmp) != nil else { throw Oops(T.r("Couldn't read the pictures")) }
        let home = Store.slug(name); try fm.moveItem(at: tmp, to: home); return home.lastPathComponent
    }
    private static func bare(_ u: URL) -> String {
        let n = u.deletingPathExtension().lastPathComponent; return n.lowercased().hasPrefix("the ") ? String(n.dropFirst(4)) : n
    }

    // MARK: a wallpaper file from macOS
    /// macOS keeps the schedule inside the file: by the sun, by the clock, or only light and dark.
    static func schedule(_ u: URL) -> (String, [String: Any])? {
        guard u.pathExtension.lowercased().hasPrefix("hei"), let s = CGImageSourceCreateWithURL(u as CFURL, nil), let m = CGImageSourceCopyMetadataAtIndex(s, 0, nil) else { return nil }
        for k in ["solar", "h24", "apr"] {
            if let v = CGImageMetadataCopyStringValueWithPath(m, nil, "apple_desktop:\(k)" as CFString) as String?, let d = Data(base64Encoded: v, options: .ignoreUnknownCharacters),
               let p = try? PropertyListSerialization.propertyList(from: d, format: nil) as? [String: Any] { return (k, p) }
        }
        return nil
    }
    static func heic(_ u: URL, _ step: @escaping (Double) -> Void) throws -> String {
        guard let (k, p) = schedule(u), let s = CGImageSourceCreateWithURL(u as CFURL, [kCGImageSourceShouldCache: false] as CFDictionary) else { throw Oops(T.r("That isn't a dynamic theme")) }
        let num = { (x: Any?) -> Double in (x as? NSNumber)?.doubleValue ?? 0 }
        var plan: [[Double]] = []
        if k == "solar" { plan = (p["si"] as? [[String: Any]] ?? []).map { [num($0["a"]), num($0["z"]), num($0["i"])] } }
        else if k == "h24" { plan = (p["ti"] as? [[String: Any]] ?? []).map { [num($0["t"]), num($0["i"])] } }
        else { let q = p["ap"] as? [String: Any] ?? p, l = num(q["l"]), d = num(q["d"]); plan = [[6, 90, l], [-6, 90, d], [6, 270, l], [-6, 270, d]] }
        let n = CGImageSourceGetCount(s)
        guard n > 0, !plan.isEmpty, plan.allSatisfy({ $0.last! >= 0 && Int($0.last!) < n }) else { throw Oops(T.r("That isn't a dynamic theme")) }
        return try build(bare(u), k == "h24" ? "time" : "solar", "apple", print(u)) { dir in
            for i in 0..<n {
                try autoreleasepool {
                    guard let im = CGImageSourceCreateImageAtIndex(s, i, [kCGImageSourceShouldCache: false] as CFDictionary) else { throw Oops(T.r("Couldn't read the pictures")) }
                    try put(im, dir, i)
                }
                step(Double(i + 1) / Double(n))
            }
            return plan
        }
    }

    // MARK: a theme file for WinDynamicDesktop (a zip with theme.json and the pictures)
    static func ddw(_ u: URL, _ step: @escaping (Double) -> Void) throws -> String {
        let fm = FileManager.default, box = fm.temporaryDirectory.appendingPathComponent("dayscape-" + UUID().uuidString)
        defer { try? fm.removeItem(at: box) }
        try fm.createDirectory(at: box, withIntermediateDirectories: true)
        let z = Process(); z.executableURL = URL(fileURLWithPath: "/usr/bin/unzip"); z.arguments = ["-qq", "-o", "-j", u.path, "-d", box.path]
        try z.run(); z.waitUntilExit()
        let all = (try? fm.contentsOfDirectory(atPath: box.path)) ?? []
        guard let meta = all.first(where: { $0.hasSuffix("theme.json") }), var d = try? Data(contentsOf: box.appendingPathComponent(meta)) else { throw Oops(T.r("That isn't a dynamic theme")) }
        if d.starts(with: [0xEF, 0xBB, 0xBF]) { d = d.dropFirst(3) }
        guard let j = try? JSONSerialization.jsonObject(with: Data(d)) as? [String: Any], let pat = (j["imageFilename"] as? String)?.components(separatedBy: "*"), pat.count == 2 else { throw Oops(T.r("That isn't a dynamic theme")) }
        let keys = ["sunrise", "day", "sunset", "night"], lists = keys.map { (j[$0 + "ImageList"] as? [Int]) ?? [] }
        let have = { (n: Int) in all.contains("\(pat[0])\(n)\(pat[1])") }, used = Array(Set(lists.joined())).filter(have).sorted()
        guard !used.isEmpty else { throw Oops(T.r("Couldn't read the pictures")) }
        return try build(j["displayName"] as? String ?? bare(u), "phases", "windd", print(u)) { dir in
            for (i, n) in used.enumerated() {
                try autoreleasepool {
                    guard let im = open(box.appendingPathComponent("\(pat[0])\(n)\(pat[1])")) else { throw Oops(T.r("Couldn't read the pictures")) }
                    try put(im, dir, i)
                }
                step(Double(i + 1) / Double(used.count))
            }
            return Dictionary(uniqueKeysWithValues: zip(keys, lists.map { $0.compactMap { used.firstIndex(of: $0) } }))
        }
    }

    // MARK: photos of one place
    /// Seconds after midnight a photo belongs to: a time in its name (beach_16_45.jpg), otherwise the camera's.
    static func taken(_ u: URL) -> Double? {
        let n = u.deletingPathExtension().lastPathComponent, r = NSRange(n.startIndex..., in: n)
        if let m = try! NSRegularExpression(pattern: "(?<!\\d)([01]?\\d|2[0-3])[_.:-]([0-5]\\d)(?:[_.:-]([0-5]\\d))?(?!\\d)").firstMatch(in: n, range: r) {
            let v = (1...3).map { i in Range(m.range(at: i), in: n).flatMap { Double(n[$0]) } ?? 0 }; return v[0] * 3600 + v[1] * 60 + v[2]
        }
        guard let s = CGImageSourceCreateWithURL(u as CFURL, nil), let p = CGImageSourceCopyPropertiesAtIndex(s, 0, nil) as? [CFString: Any],
              let t = (p[kCGImagePropertyExifDictionary] as? [CFString: Any])?[kCGImagePropertyExifDateTimeOriginal] as? String else { return nil }
        let v = (t.split(separator: " ").last ?? "").split(separator: ":").compactMap { Double($0) }
        return v.count == 3 ? v[0] * 3600 + v[1] * 60 + v[2] : nil
    }
    /// Dawn, day, dusk or night in the name: 0–3.
    static func word(_ u: URL) -> Int? {
        let n = Set(u.deletingPathExtension().lastPathComponent.lowercased().split { !$0.isLetter }.map(String.init))
        return [["dawn", "sunrise", "morning"], ["day", "light", "noon"], ["dusk", "sunset", "evening"], ["night", "dark"]].firstIndex { !n.isDisjoint(with: $0) }
    }
    /// 0 sunrise, 1 day, 2 sunset, 3 night: where picture i of n goes when they are spread over the day.
    static func part(_ i: Int, _ n: Int) -> Int { n == 2 ? [1, 3][i] : (0..<4).first { i < ($0 + 1) * n / 4 } ?? 3 }

    static func photos(_ name: String, _ us: [URL], _ times: [Double]?, _ step: @escaping (Double) -> Void) throws -> String {
        try build(name, times == nil ? "phases" : "time", "photos", "") { dir in
            for (i, u) in us.enumerated() {
                try autoreleasepool { guard let im = open(u) else { throw Oops(T.r("Couldn't read the pictures")) }; try put(im, dir, i) }
                step(Double(i + 1) / Double(us.count))
            }
            if let t = times { return t.enumerated().map { [$0.element / 86400, Double($0.offset)] }.sorted { $0[0] < $1[0] } }
            let n = us.count; var e = (0..<4).map { k in (0..<n).filter { part($0, n) == k } }
            if e[0].isEmpty { e[0] = [n - 1, 0] }
            if e[2].isEmpty { e[2] = [e[1].last ?? 0, n - 1] }
            return ["sunrise": e[0], "day": e[1], "sunset": e[2], "night": e[3]]
        }
    }

    // MARK: one photo, a whole day
    /// Night blue, pink dawn, the photo itself, golden hour, purple dusk: (brightness, saturation, coloured light, how much of it, contrast)
    private static let grades: [(Double, Double, [Double]?, Double, Double)] = [
        (0.85, 0.45, [55, 75, 165], 0.9, 1.08), (0.95, 0.9, [255, 165, 185], 0.5, 1), (1, 1, nil, 0, 1), (1, 1.15, [255, 185, 105], 0.6, 1.05), (0.85, 0.85, [165, 105, 205], 0.75, 1.04)]
    static func one(_ u: URL, _ step: @escaping (Double) -> Void) throws -> String {
        guard let im = open(u) else { throw Oops(T.r("Couldn't read the pictures")) }
        var px = [UInt8](repeating: 0, count: 64 * 64)
        CGContext(data: &px, width: 64, height: 64, bitsPerComponent: 8, bytesPerRow: 64, space: CGColorSpaceCreateDeviceGray(), bitmapInfo: 0)?.draw(im, in: CGRect(x: 0, y: 0, width: 64, height: 64))
        let mean = px.reduce(0.0) { $0 + Double($1) } / 255 / Double(px.count), luma = [0.299, 0.587, 0.114]
        let ctx = CIContext(options: [.workingColorSpace: NSNull(), .cacheIntermediates: false]), src = CIImage(cgImage: im), space = im.colorSpace?.model == .rgb ? im.colorSpace! : CGColorSpaceCreateDeviceRGB()
        return try build(bare(u), "phases", "one-photo", "") { dir in
            for (i, g) in grades.enumerated() {
                try autoreleasepool {
                    let row = { (c: Int) -> (CIVector, Double) in                 // saturation, contrast, coloured light and brightness in one step
                        let k = g.0 * (1 - g.3 + g.3 * ((g.2?[c] ?? 255) / 255)) * g.4
                        let w = (0..<3).map { k * ((1 - g.1) * luma[$0] + ($0 == c ? g.1 : 0)) }
                        return (CIVector(x: w[0], y: w[1], z: w[2], w: 0), k / g.4 * (1 - g.4) * mean)
                    }
                    let r = (0..<3).map(row)
                    let out = src.applyingFilter("CIColorMatrix", parameters: ["inputRVector": r[0].0, "inputGVector": r[1].0, "inputBVector": r[2].0, "inputBiasVector": CIVector(x: r[0].1, y: r[1].1, z: r[2].1, w: 0)])
                    guard let c = ctx.createCGImage(out, from: src.extent, format: .RGBA8, colorSpace: space) else { throw Oops(T.r("Couldn't read the pictures")) }
                    try put(c, dir, i)
                }
                step(Double(i + 1) / 5)
            }
            return ["night": [0], "sunrise": [1], "day": [2], "sunset": [3, 4]]
        }
    }
}
