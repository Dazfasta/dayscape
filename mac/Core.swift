// Dayscape for macOS: the sun, the themes and which picture belongs to which moment. No windows in here.
import AppKit
import Foundation
import ImageIO
import Darwin.membership

let VERSION = "0.1.22"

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

// MARK: - the sun that crosses the sky
/// A landscape with "sun": [x in the middle of the day, how far to each side, horizon, highest, lift at sunrise, radius] in its
/// theme.json and a sunmask.png (white = sky) gets a sun that rises to the right and sets to the left. Parts of the picture, y from the top.
enum SunArt {
    static let tops = [8.0, 33, 62]
    // height, disc, glow, strength of the glow, how solid the disc is
    static let table: [[Double]] = [[-3.5, 255, 120, 80, 255, 100, 80, 0, 0], [-1.5, 255, 140, 90, 255, 125, 90, 0.45, 0.7], [0, 255, 206, 132, 255, 170, 104, 0.7, 1],
        [4, 255, 236, 180, 255, 200, 125, 0.7, 1], [12, 255, 248, 215, 255, 228, 165, 0.45, 1], [33, 255, 253, 240, 255, 244, 215, 0.28, 1]]
    struct Look { let x, y, r, strength, solid: Double, disc, glow: [Double] }

    /// Soft uneven rays out to 9 radii, in a square 20 radii wide: as a mask, and as white with alpha for SwiftUI.
    static let rays: (mask: CGImage, white: CGImage)? = {
        let n = 400; var way = [Double](repeating: 0, count: 1440)
        for k in 0..<14 {
            let c = -Double.pi + 2 * .pi * (Double(k) + 0.35 * sin(Double(k) * 2.4)) / 14, half = 0.07 + 0.035 * sin(Double(k) * 1.7 + 1)
            for i in 0..<1440 {
                let turn = (Double(i) * .pi / 720 - c).truncatingRemainder(dividingBy: 2 * .pi)
                let off = abs((turn + 2 * .pi).truncatingRemainder(dividingBy: 2 * .pi) - .pi)
                if off < half { way[i] = max(way[i], pow(1 - off / half, 0.8) * (0.65 + 0.35 * sin(Double(k) * 3.1))) }
            }
        }
        var gray = [UInt8](repeating: 0, count: n * n), white = [UInt8](repeating: 0, count: n * n * 4)
        for j in 0..<n { for i in 0..<n {
            let u = (Double(i) + 0.5) / Double(n) * 20 - 10, v = (Double(j) + 0.5) / Double(n) * 20 - 10, d = hypot(u, v)
            if d <= 1 || d >= 9 { continue }
            let q = UInt8(255 * way[Int((atan2(v, u) + .pi) * 720 / .pi) % 1440] * min(1, (d - 1) / 0.8) * pow(1 - d / 9, 2.4))
            gray[j * n + i] = q; for c in 0..<4 { white[(j * n + i) * 4 + c] = q }
        } }
        guard let a = CGDataProvider(data: Data(gray) as CFData), let b = CGDataProvider(data: Data(white) as CFData),
              let m = CGImage(width: n, height: n, bitsPerComponent: 8, bitsPerPixel: 8, bytesPerRow: n, space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.none.rawValue), provider: a, decode: nil, shouldInterpolate: true, intent: .defaultIntent),
              let w = CGImage(width: n, height: n, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: n * 4, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.premultipliedLast.rawValue), provider: b, decode: nil, shouldInterpolate: true, intent: .defaultIntent) else { return nil }
        return (m, w)
    }()

    /// The mask of a landscape at 1280 wide, kept: for the window, and to see how much of the sun is hidden.
    final class Sky { let image: CGImage, bytes: [UInt8], w: Int, h: Int; init(_ i: CGImage, _ b: [UInt8], _ w: Int, _ h: Int) { image = i; bytes = b; self.w = w; self.h = h } }
    private static let skies = NSCache<NSString, Sky>()
    static func sky(_ mask: URL) -> Sky? {
        let made = (try? FileManager.default.attributesOfItem(atPath: mask.path))?[.modificationDate] as? Date, key = "\(mask.path) \(made?.timeIntervalSince1970 ?? 0)" as NSString
        if let s = skies.object(forKey: key) { return s }
        let w = 1280, h = 720; var b = [UInt8](repeating: 0, count: w * h)
        guard let s = CGImageSourceCreateWithURL(mask as CFURL, nil), let m = CGImageSourceCreateImageAtIndex(s, 0, nil) else { return nil }
        let image = b.withUnsafeMutableBytes { p -> CGImage? in
            guard let c = CGContext(data: p.baseAddress, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w, space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGImageAlphaInfo.none.rawValue) else { return nil }
            c.interpolationQuality = .high; c.draw(m, in: CGRect(x: 0, y: 0, width: w, height: h)); return c.makeImage()
        }
        guard let i = image else { return nil }
        let out = Sky(i, b, w, h); skies.setObject(out, forKey: key); return out
    }
    /// 0 until about half the sun is covered, 1 when only an edge is left, 0 again when it is deep behind something.
    static func hiding(_ l: Look, _ mask: URL) -> Double {
        guard let s = sky(mask) else { return 0 }
        var near = 0.0, wide = 0.0, n = 0.0, w = 0.0; let r = l.r * Double(s.w)
        for j in 0..<50 { for i in 0..<50 {
            let u = (Double(i) - 24.5) / 10, v = (Double(j) - 24.5) / 10, d = hypot(u, v); if d >= 2.5 { continue }
            let x = Int(l.x * Double(s.w) + u * r), y = Int(l.y * Double(s.h) + v * r)
            let open = x < 0 || y < 0 || x >= s.w || y >= s.h ? 1 : Double(s.bytes[y * s.w + x]) / 255          // above the picture it is all sky
            wide += open; w += 1; if d < 1 { near += open; n += 1 }
        } }
        let t = max(0, min(1, (1 - near / n - 0.45) / 0.3))
        return t * t * (3 - 2 * t) * min(1, wide / w / 0.35) * l.solid
    }
    /// nil at night. 'entry' is the moment the picture is from.
    static func look(_ entry: String, _ place: [Double]) -> Look? {
        guard place.count == 6, let kind = entry.first, kind != "n" else { return nil }
        let h: Double, alt: Double
        if kind == "d" {
            let p = entry.dropFirst().split(separator: ":")
            guard p.count == 2, let i = Int(p[0]), tops.indices.contains(i), let u = Double(p[1]) else { return nil }
            h = u; alt = tops[i] * cos(u * .pi / 2)
        } else {
            guard let v = Double(entry.dropFirst()) else { return nil }
            h = kind == "a" ? -1 + v * 0.012 : 1 - v * 0.012; alt = v
        }
        guard alt > table[0][0], h > -1.1, h < 1.1 else { return nil }
        let low = place[2] - place[4] * min(1, max(0, -h))
        var k = 1; while k < table.count - 1 && alt > table[k][0] { k += 1 }
        let f = max(0, min(1, (alt - table[k - 1][0]) / (table[k][0] - table[k - 1][0])))
        let v = (0..<9).map { table[k - 1][$0] + (table[k][$0] - table[k - 1][$0]) * f }
        return Look(x: place[0] - place[1] * h, y: alt > 0 ? low - (low - place[3]) * pow(alt / 33, 0.75) : low - alt * 0.012,
                    r: place[5], strength: v[7], solid: v[8], disc: v[1...3].map { $0 / 255 }, glow: v[4...6].map { $0 / 255 })
    }
}

// MARK: - tonight's moon, where you live
/// A landscape with "moon": [x, y, radius] in its theme.json gets the real moon there while it is up: bright at night,
/// pale in the daytime. "water": [[x, y, half width], …] are the glints it makes, and a night without a moon is a little darker.
/// The code says how it looks: strength 0–8 + 9 * (lit part 0–40, or 41 = a blood moon, + 42 * (tilt / 15° + 24 * (how much darker 0–8, or 9 = in the daytime,
/// + 10 * (size 0–4, from how far away it is, + 5 * (how far along its way 0–13))))).
enum Moon {
    /// Its height, how much of it is lit (0–1) and which way the lit side points (degrees from straight up, to the left).
    /// Good to about half a degree: plenty for a wallpaper.
    static func position(_ t: Date, _ lat: Double, _ lon: Double) -> (alt: Double, lit: Double, tilt: Double) {
        let r = Double.pi / 180, d = (t.timeIntervalSince1970 - 946_728_000) / 86400
        let turn = { (a: Double, b: Double) -> Double in (a + b * d).truncatingRemainder(dividingBy: 360) }
        let m = turn(134.963, 13.064993) * r, f = turn(93.272, 13.229350) * r, e = turn(297.850, 12.190749) * r, s = turn(357.529, 0.98560028) * r
        let l1 = 6.289 * sin(m) + 1.274 * sin(2 * e - m) + 0.658 * sin(2 * e)
        let l2 = 0.214 * sin(2 * m) - 0.186 * sin(s) - 0.114 * sin(2 * f)
        let lo = (turn(218.316, 13.176396) + l1 + l2) * r
        let b1 = 5.128 * sin(f) + 0.281 * sin(m + f), b2 = 0.278 * sin(m - f) + 0.173 * sin(2 * e - f), la = (b1 + b2) * r
        let so = (turn(280.460, 0.9856474) + 1.915 * sin(s) + 0.020 * sin(2 * s)) * r, o = 23.439 * r
        let ra = atan2(sin(lo) * cos(o) - tan(la) * sin(o), cos(lo)), de = asin(sin(la) * cos(o) + cos(la) * sin(o) * sin(lo))
        let ra0 = atan2(sin(so) * cos(o), cos(so)), de0 = asin(sin(o) * sin(so))
        let h = turn(280.46062 + lon, 360.98564737) * r - ra, p = lat * r
        let a = asin(sin(p) * sin(de) + cos(p) * cos(de) * cos(h)), lit = (1 - cos(la) * cos(lo - so)) / 2
        let bright = atan2(cos(de0) * sin(ra0 - ra), sin(de0) * cos(de) - cos(de0) * sin(de) * cos(ra0 - ra))
        let lean = abs(lat) < 89.9 ? atan2(sin(h), tan(p) * cos(de) - sin(de) * cos(h)) : 0
        let tilt = ((bright - lean) / r).truncatingRemainder(dividingBy: 360)
        return (a / r - 0.95 * cos(a), lit, tilt < 0 ? tilt + 360 : tilt)
    }
    static func ease(_ a: Double, _ b: Double, _ x: Double) -> Double { let t = max(0, min(1, (x - a) / (b - a))); return t * t * (3 - 2 * t) }

    /// How far away it is, in km: 357 000 – 407 000 from the middle of the Earth.
    static func far(_ t: Date) -> Double {
        let r = Double.pi / 180, d = (t.timeIntervalSince1970 - 946_728_000) / 86400
        let m = (134.963 + 13.064993 * d).truncatingRemainder(dividingBy: 360) * r, e = (297.850 + 12.190749 * d).truncatingRemainder(dividingBy: 360) * r
        let near = 20905 * cos(m) + 3699 * cos(2 * e - m) + 2956 * cos(2 * e)
        return 385001 - near
    }
    /// Every total eclipse of the moon until 2050, in minutes since 1970 (from NASA's list): a blood moon where the moon is up then.
    private static let blood: [Double] = [29542294, 31031573, 31285643, 31541683, 32775314, 33028983, 33285313, 33539696, 34773013, 35028172, 35283721,
                                          37027426, 37281304, 38515112, 38770671, 39025178, 39281000, 40514486, 40768475, 41024573, 42258152, 42511881]

    private static var ups: [String: Double] = [:]
    private static func up(_ k: Double, _ lat: Double, _ lon: Double) -> Double {
        let key = "\(k) \(lat) \(lon)"; if let a = ups[key] { return a }
        if ups.count > 4000 { ups = [:] }
        let a = position(Date(timeIntervalSince1970: k * 1200), lat, lon).alt; ups[key] = a; return a
    }
    private static var tops: [String: (n: Int, up: Double, down: Double)] = [:]
    /// Lit part (41 = red) + 42 * (tilt + 24 * 10 * size), and when it rises and sets. Its looks are taken when it stands highest: the same from moonrise to moonset, so it never jumps. (Main thread.)
    private static func shape(_ t: Date, _ lat: Double, _ lon: Double) -> (n: Int, up: Double, down: Double) {
        var k = (t.timeIntervalSince1970 / 1200).rounded(.down); let key = "\(k) \(lat) \(lon)"
        if let n = tops[key] { return n }
        while true { let h = up(k, lat, lon); if up(k + 1, lat, lon) > h { k += 1 } else if up(k - 1, lat, lon) > h { k -= 1 } else { break } }
        let p = position(Date(timeIntervalSince1970: k * 1200), lat, lon), away = far(Date(timeIntervalSince1970: k * 1200)) - 6371 * sin(p.alt * .pi / 180)
        let near = (378000 / away - 1) * 2 / 0.07 + 2.5, size = max(0, min(4, Int(near.rounded(.down))))       // from where you stand; the difference is drawn twice as big as it is
        let red = blood.contains { m in abs(k * 20 - m) < 740 && [-1.0, 0, 1].contains { (n: Double) -> Bool in up((m / 20).rounded(.down) + n, lat, lon) > 0 } }
        let lit = red ? 41 : Int((p.lit * 40).rounded()), lean = Int((p.tilt / 15).rounded()) % 24
        let n = lit + 42 * lean + turn * 10 * size
        var a = k, b = k + 1
        while a > k - 38, up(a - 1, lat, lon) > 0 { a -= 1 }
        while b < k + 38, up(b, lat, lon) > 0 { b += 1 }
        if tops.count > 1000 { tops = [:] }
        let s = (n: n, up: a * 1200, down: b * 1200); tops[key] = s; return s
    }
    /// What it does to the picture 'sec' seconds into the day.
    static func code(_ day0: Date, _ sec: Double, _ lat: Double, _ lon: Double) -> Int {
        let t = day0.addingTimeInterval(sec), alt = position(t, lat, lon).alt, high = Sun.altitude(t, lat, lon), s = shape(t, lat, lon), lit = Double(min(40, s.n % 42)) / 40
        let gone = (t.timeIntervalSince1970 - s.up) / (s.down - s.up), way = max(0, min(13, Int((gone * 14).rounded(.down))))
        let n = s.n + look * (lat >= 0 ? way : 13 - way)       // from left to right, the other way south of the equator
        if high > -4 {                                       // pale in a light sky; a thin one can't be seen at all
            let q = Int((8 * ease(2, 14, alt) * ease(0.1, 0.5, lit)).rounded())
            return q > 0 ? q + 9 * (n + turn * 9) : 0
        }
        let night = ease(2, 9, -high), q = lit > 0 ? Int((8 * ease(-0.5, 7, alt) * (0.15 + 0.85 * night)).rounded()) : 0
        let dark = Int((8 * night * (1 - Double(q) / 8 * pow(lit, 0.6))).rounded())
        return q + 9 * ((q > 0 ? n : 0) + turn * dark)
    }
    private static let turn = 42 * 24, look = 42 * 24 * 10 * 5      // where 'how much darker' and 'how far along' start in the code
    /// The same landscape on several screens: each moon keeps to its own part of the way across the sky, so it doesn't look like one picture copied.
    /// 'part' = number from the left, how many.
    static func share(_ code: Int, _ part: (k: Int, of: Int)?) -> Int {
        guard let p = part, p.of > 1, code % 9 > 0 else { return code }
        let step = 9 * look, way = code / step
        return code % step + step * (10 * p.k / (p.of - 1) + way * 4 / 14)
    }
    /// The parts of the screens that show the same landscape with a moon. 'has' = screen, where it is, landscape.
    static func shares(_ has: [(key: String, frame: CGRect, theme: String)]) -> [String: (k: Int, of: Int)] {
        var all: [String: (k: Int, of: Int)] = [:]
        for (_, g) in Dictionary(grouping: has, by: { $0.theme }) where g.count > 1 {
            let row = g.sorted { $0.frame.minX != $1.frame.minX ? $0.frame.minX < $1.frame.minX : $0.frame.maxY > $1.frame.maxY }
            for (i, s) in row.enumerated() { all[s.key] = (k: i, of: row.count) }
        }
        return all
    }
    static func isDay(_ code: Int) -> Bool { code / 9 / turn % 10 == 9 }
    static func isRed(_ code: Int) -> Bool { code / 9 % 42 > 40 && !isDay(code) }
    /// Its size compared with the place made for it.
    static func scale(_ code: Int) -> Double { let k = code / 9 / turn / 10 % 5; return 0.8 * (0.86 + 0.07 * Double(k)) }
    /// How far from its place it is just then, on a low arc: highest in the middle of the night.
    static func moved(_ place: [Double], _ code: Int) -> (x: Double, y: Double) {
        let step: Int = code / 9 / look
        let way: Double = Double(step) / 13, wide: Double = place[4] - place[3]
        let side: Double = 2 * way - 1, x: Double = place[3] + wide * way
        return (x, 0.035 * side * side)
    }
    static func shine(_ code: Int) -> [Double] {
        let rgb: [Double] = isRed(code) ? [214, 120, 84] : [236, 238, 232]
        return rgb.map { $0 / 255 }
    }
    /// How much darker the land is without moonlight, 0–8.
    static func dark(_ code: Int) -> Int { isDay(code) ? 0 : code / 9 / turn % 10 }
    private static let glint: [(Double, Double)] = [(-1, 0), (-0.3, -1), (0.4, -1), (1, 0), (0.3, 1), (-0.4, 1)]
    /// Its glints on the water, as corners with y from the top, and how strong they are.
    static func water(_ code: Int, _ place: [Double], _ size: CGSize) -> (shapes: [[CGPoint]], strength: Double) {
        guard place.count > 7, code % 9 > 0, !isDay(code) else { return ([], 0) }
        let w = max(Double(size.width), Double(size.height) * 16 / 9), h = w * 9 / 16, x0 = (Double(size.width) - w) / 2, y0 = (Double(size.height) - h) / 2
        var all: [[CGPoint]] = []
        let dx = moved(place, code).x
        for i in stride(from: 5, to: place.count - 2, by: 3) {
            let across: Double = place[i] + dx, a: Double = place[i + 2] * w
            let x: Double = x0 + across * w, y: Double = y0 + place[i + 1] * h
            let t: Double = max(0.0008 * w, a * 0.038)
            all.append(glint.map { CGPoint(x: x + $0.0 * a, y: y + $0.1 * t) })
        }
        let lit = Double(min(40, code / 9 % 42)) / 40, q = Double(code % 9) / 8
        return (all, 0.6 * q * (0.35 + 0.65 * lit))
    }
    /// The curve that takes the moonlight away but leaves the lamps.
    static func shade(_ dark: Int) -> [UInt8] {
        let f = 1 - 0.0375 * Double(dark); return (0..<256).map { let v = Double($0) / 255; return UInt8((255 * v * (f + (1 - f) * v * v)).rounded()) }
    }

    private static let seas: [(Double, Double, Double)] = [(-0.32, -0.30, 0.27), (0.18, -0.52, 0.13), (0.36, 0.08, 0.21), (-0.12, 0.40, 0.17), (-0.58, 0.22, 0.12), (0.42, 0.52, 0.10), (0.02, -0.08, 0.09)]
    /// Where it goes when the whole picture (16:9) fills 'size' and what sticks out is cut away evenly. y from the top. nil: no room.
    static func spot(_ place: [Double], _ size: CGSize, _ code: Int) -> (x: Double, y: Double, r: Double)? {
        guard place.count >= 5, size.width > 0, size.height > 0 else { return nil }
        let w = max(Double(size.width), Double(size.height) * 16 / 9), h = w * 9 / 16, r = place[2] * w * scale(code), d = moved(place, code)
        let x0: Double = (Double(size.width) - w) / 2, y0: Double = (Double(size.height) - h) / 2
        let x: Double = x0 + (place[0] + d.x) * w, y: Double = y0 + (place[1] + d.y) * h
        let low = max(0, 1.3 * r - y)                        // a very wide screen cuts the top away: a little lower then
        return low > 0.045 * h || x < r || x > Double(size.width) - r ? nil : (x, y + low, r)
    }
    /// No stars through the moon: the sky behind it without details (4 × 4 fields, softly joined). y from the top.
    static func calm(_ c: CGContext, _ cx: Double, _ cy: Double, _ r: Double, _ high: Double, _ q: Double) {
        let box = CGRect(x: cx - r, y: cy - r, width: 2 * r, height: 2 * r).integral
        guard let part = c.makeImage()?.cropping(to: box),
              let few = CGContext(data: nil, width: 4, height: 4, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else { return }
        few.interpolationQuality = .high; few.draw(part, in: CGRect(x: 0, y: 0, width: 4, height: 4))
        guard let sky = few.makeImage() else { return }
        let to = CGRect(x: box.minX, y: CGFloat(high) - box.maxY, width: box.width, height: box.height)
        c.saveGState(); c.addEllipse(in: CGRect(x: cx - r, y: high - cy - r, width: 2 * r, height: 2 * r)); c.clip()
        c.setAlpha(CGFloat(q)); c.interpolationQuality = .high; c.draw(sky, in: to); c.restoreGState()
    }
    /// Draws it at full strength times 'q', with y counted from the bottom like everything in Core Graphics.
    static func draw(_ c: CGContext, _ code: Int, _ cx: Double, _ cy: Double, _ full: Double, _ q: Double) {
        let r = full * (isDay(code) ? 0.5 : 1)              // in the daytime just a hint
        let n = code / 9, lit = Double(min(40, n % 42)) / 40, tilt = Double(n / 42 % 24) * 15 * .pi / 180, day = isDay(code), red = isRed(code), space = CGColorSpaceCreateDeviceRGB()
        let rgb = { (r: Double, g: Double, b: Double, a: Double) -> CGColor in CGColor(colorSpace: space, components: [r / 255, g / 255, b / 255, a].map { CGFloat($0) })! }
        let mid = CGPoint(x: cx, y: cy), k = 40, disc = { (x: Double, y: Double, r: Double) -> CGRect in CGRect(x: x - r, y: y - r, width: 2 * r, height: 2 * r) }
        var colors: [CGColor] = [], at: [CGFloat] = []       // its light on the sky
        for i in 0...k {
            let f = Double(i) / Double(k), a = 0.31 * (0.25 + 0.75 * lit) * q * q * pow(1 - ease(0.7, 5.8, f * 5.8), 2)
            colors.append(red ? rgb(205, 88, 52, a) : rgb(150, 178, 235, a)); at.append(CGFloat(f))
        }
        if !day, let g = CGGradient(colorsSpace: space, colors: colors as CFArray, locations: at) { c.drawRadialGradient(g, startCenter: mid, startRadius: 0, endCenter: mid, endRadius: CGFloat(5.8 * r), options: []) }
        let rx = -sin(tilt), ry = cos(tilt)                   // towards the lit side
        let point = { (u: Double, v: Double) -> CGPoint in CGPoint(x: cx + r * (u * rx + v * ry), y: cy + r * (u * ry - v * rx)) }
        var edge: [CGPoint] = []                              // along the rim, then back where day meets night on it
        for d in stride(from: -90.0, through: 90, by: 3) { edge.append(point(cos(d * .pi / 180), sin(d * .pi / 180))) }
        for d in stride(from: 87.0, through: -87, by: -3) { edge.append(point((1 - 2 * lit) * cos(d * .pi / 180), sin(d * .pi / 180))) }
        c.saveGState(); c.addLines(between: edge); c.closePath(); c.clip(); c.setAlpha(CGFloat(q * (day ? 0.07 : 1))); c.beginTransparencyLayer(auxiliaryInfo: nil)
        if day { c.setBlendMode(.copy) }                      // the sky shines through its seas
        c.setFillColor(day ? rgb(250, 251, 252, 1) : red ? rgb(208, 98, 60, 1) : rgb(210, 209, 198, 1)); c.fill(disc(cx, cy, r + 2))
        c.setFillColor(day ? rgb(250, 251, 252, 0.84) : red ? rgb(172, 72, 46, 1) : rgb(188, 187, 179, 1)); for s in seas { c.fillEllipse(in: disc(cx + s.0 * r, cy - s.1 * r, s.2 * r)) }
        c.endTransparencyLayer(); c.restoreGState()
    }
    private static var art: [Int: CGImage] = [:]
    /// The moon alone, for the window: 12 × 12 of its radii, transparent around.
    static func image(_ code: Int) -> CGImage? {
        let n = code % (9 * look); if let i = art[n] { return i }
        guard let c = CGContext(data: nil, width: 480, height: 480, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        draw(c, code, 240, 240, 40, Double(code % 9) / 8); if art.count > 16 { art = [:] }
        art[n] = c.makeImage(); return art[n]
    }
}

// MARK: - a theme
/// The entries say where in the day each picture belongs: n0–n1 the night, a-14…a0 dawn by the sun's height,
/// p0…p-14 dusk, d0:-1…1 / d1:-1…1 sunrise to sunset on a low winter sun or an ordinary one.
struct Theme: Identifiable, Equatable {
    let id: String, name: String, entries: [String], dir: URL
    /// Not Dayscape's own: "solar" [[the sun's height, its direction, picture]], "time" [[part of the day, picture]],
    /// "phases" [sunrise, day, sunset, night] with the pictures of each
    var kind = "light", plan: [[Double]] = [], count = 0, edition = 1, source = "", print = "", stamp = 0, moon: [Double] = []
    var sun: [Double] = []
    var starter = false                                    // only the first few pictures so far: the rest is on its way
    var mask: URL { dir.appendingPathComponent("sunmask.png") }
    /// Is there a sun to draw in picture i?
    func shines(_ i: Int) -> Bool { !sun.isEmpty && entries.indices.contains(i) && SunArt.look(entries[i], sun) != nil }
    func sunMoved(_ a: Int, _ b: Int) -> Bool {
        guard shines(a), shines(b), let p = SunArt.look(entries[a], sun), let q = SunArt.look(entries[b], sun) else { return false }
        return hypot(p.x - q.x, (p.y - q.y) * 9 / 16) > sun[5] * 0.4
    }
    var light: Bool { kind == "light" }
    /// Made by Dayscape, also when it isn't in the list of this version.
    var ours: Bool { source == "originals" }
    /// The name to show: a landscape that still has its older pictures says so.
    var title: String { ours && !starter && edition < Landscape.edition(name) ? name + " (old)" : name }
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
        var t = Theme(id: dir.lastPathComponent, name: name, entries: e, dir: dir, kind: kind, plan: plan, count: n, edition: j["edition"] as? Int ?? 1,
                     source: j["source"] as? String ?? "", print: j["fp"] as? String ?? "", stamp: Int(made.timeIntervalSince1970), moon: kind == "light" && (j["moon"] as? [Double])?.count == 3 ? j["moon"] as! [Double] + ((j["arc"] as? [Double]).flatMap { $0.count == 2 ? $0 : nil } ?? [-0.075, 0.075]) + (j["water"] as? [[Double]] ?? []).filter { $0.count == 3 }.flatMap { $0 } : [])
        t.starter = kind == "light" && j["starter"] as? Bool == true
        if kind == "light", let p = j["sun"] as? [Double], p.count == 6, FileManager.default.fileExists(atPath: t.mask.path) { t.sun = p }
        return t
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

    /// The pictures a landscape starts with: the one for right now, and the rest of the day around it. In order.
    static func six(_ entries: [String], _ now: Date, _ p: Place) -> [Int] {
        let t = Theme(id: "", name: "", entries: entries, dir: Store.themes), day0 = Calendar.current.startOfDay(for: now), ms = t.moments(day0, p.lat, p.lon)
        let val = { (i: Int) -> Double in Double(entries[i].dropFirst(entries[i].first == "d" ? 3 : 1)) ?? 0 }
        var out = [("n", 0.5), ("a", 0), ("d", -0.5), ("d", 0), ("d", 0.5), ("p", 0)].compactMap { (kind: Character, x: Double) in
            ms.map { $0.pic }.filter { entries[$0].first == kind }.min { abs(val($0) - x) < abs(val($1) - x) } }
        let here = pick(ms, now.timeIntervalSince(day0)).pic
        if !out.contains(here), let k = out.indices.filter({ entries[out[$0]].first == entries[here].first }).min(by: { abs(val(out[$0]) - val(here)) < abs(val(out[$1]) - val(here)) }) { out[k] = here }   // in place of the nearest one of its kind: night stays night
        return Array(Set(out)).sorted()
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
            if slow < 3600 || starter { let p = Theme.pick(ms, sec).pic; return (p, p, 0, 0) }
            let long = gap(a.at, b.at)
            if long > 3, sunMoved(a.pic, b.pic) { return (a.pic, b.pic, max(0, min(1, (gap(a.at, sec) - (long - 3)) / 3)), 3) }     // a slow fade would show two suns
            return (a.pic, b.pic, long > 0 ? min(1, gap(a.at, sec) / long) : 0, long)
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
        if starter { return ms }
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
        if starter, let d = entries.indices.filter({ entries[$0].first == "d" }).min(by: { abs(Double(entries[$0].dropFirst(3))!) < abs(Double(entries[$1].dropFirst(3))!) }) { return (d, near("n", 0.5)) }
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
    static func edition(_ name: String) -> Int { 5 }                     // a higher number: those with older pictures are offered the new ones
    private var from: String { "v0.1.19" }                   // the release they are in
    static let all = [Landscape(name: "Petra", mb: 409, key: "petra"),
                      Landscape(name: "Angkor Wat", mb: 380, key: "angkor-wat"),
                      Landscape(name: "Maja", mb: 448, key: "maja"),
                      Landscape(name: "Victoria Falls", mb: 524, key: "victoria-falls"),
                      Landscape(name: "Everbay", mb: 355, key: "everbay"),
                      Landscape(name: "Great Wall", mb: 436, key: "great-wall"),
                      Landscape(name: "Fuji", mb: 645, key: "fuji"),
                      Landscape(name: "Oasis", mb: 558, key: "oasis"),
                      Landscape(name: "Fjord", mb: 435, key: "fjord"),
                      Landscape(name: "Canyon", mb: 466, key: "canyon"),
                      Landscape(name: "Winter Lake", mb: 558, key: "winter-lake"),
                      Landscape(name: "Pyramids", mb: 404, key: "pyramids")]
    var zip: URL { URL(string: "https://github.com/Dazfasta/dayscape/releases/download/\(from)/theme-\(key).zip")! }
    func thumb(_ part: String) -> URL { URL(string: "https://raw.githubusercontent.com/Dazfasta/dayscape/\(from)/themes/\(key)-\(part).jpg")! }
}

// MARK: - what you have chosen, kept in one small file
struct Place: Codable, Equatable { var name: String, lat: Double, lon: Double }
struct Held: Codable, Equatable { var theme: String, pic: Int, moon: Int? = nil }      // the moon of that moment, before it is shared between screens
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
    var oneForAll: Bool?                  // … the same one on every screen (nothing = one of its own for each)
    var size: Int?                        // height of the pictures made (nothing = the screen's own, -1 = as big as they come)
    var dark: Bool?, wasDark: Bool?       // the Mac turns dark at sunset
    var style: String?, language: String?, hideIcon: Bool?, noMoon: Bool?
    var login: Bool?                      // start at login: nil = not set up yet, false = you said no
    var moonless: [String]?               // screens where you hid the moon (noMoon = on all of them)
    func moon(on key: String) -> Bool { noMoon != true && !(moonless ?? []).contains(key) }
    var noSun: Bool?, sunless: [String]?  // the sun: chosen like the moon
    func sun(on key: String) -> Bool { noSun != true && !(sunless ?? []).contains(key) }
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
final class Fetch {
    private let item: Landscape, progress: (Double, String) -> Void, done: (String?) -> Void
    private var pull: Puller!, finished = false
    /// hold: somebody waits for another download, so pause this one for now
    /// started: the first few pictures are here and the landscape can be used; the rest comes after
    init(_ item: Landscape, place: Place = Store.guess(), hold: @escaping () -> Bool = { false }, started: (() -> Void)? = nil, progress: @escaping (Double, String) -> Void, done: @escaping (String?) -> Void) {
        self.item = item; self.progress = progress; self.done = done
        let fm = FileManager.default, part = Store.themes.appendingPathComponent(".part-" + item.key)
        try? fm.createDirectory(at: Store.themes, withIntermediateDirectories: true)
        for f in (try? fm.contentsOfDirectory(at: Store.themes, includingPropertiesForKeys: [.contentModificationDateKey])) ?? [] where f.lastPathComponent.hasPrefix(".part-") {      // half a download nobody came back to
            if let d = (try? f.resourceValues(forKeys: [.contentModificationDateKey]))?.contentModificationDate, d.timeIntervalSinceNow < -14 * 86400 { try? fm.removeItem(at: f) }
        }
        let room = (try? Store.themes.resourceValues(forKeys: [.volumeAvailableCapacityForImportantUsageKey]))?.volumeAvailableCapacityForImportantUsage ?? 0
        if room > 0, room + Puller.soFar(part) < Int64(2 * item.mb + 100) * 1_000_000 { DispatchQueue.main.async { done(T.r("There isn't enough space on the disk")) }; return }      // the zip and the pictures, for a moment both
        pull = Puller(item.zip, part, hold: hold, step: { got, size, what in progress(size > 0 ? 0.97 * Double(got) / Double(size) : 0, Fetch.words(got, size, what)) },
                      done: { [self] e in
                          if let e = e { return end(e == .stopped ? "" : e == .disk ? T.r("Couldn't save the pictures. Is there enough space on the disk?") : T.r("Couldn't download. Check your internet connection and try again.")) }
                          progress(0.97, T.r("Unpacking…"))
                          DispatchQueue.global(qos: .userInitiated).async { self.unpack(part) }
                      })
        if let started = started, !fm.fileExists(atPath: Store.themes.appendingPathComponent(item.id).path) {
            pull.lead = { [weak self] pull in self?.lead(pull, part, place) { DispatchQueue.main.async(execute: started) } }
        }
        pull.start()
    }
    /// Makes a small theme of the first pictures while the rest of the zip is still on its way. Anything odd: then all of it at once, as before.
    private func lead(_ pull: Puller, _ zip: URL, _ place: Place, _ started: @escaping () -> Void) {
        pull.need([0..<1, max(0, pull.size - (1 << 20))..<pull.size]) { [self] in          // what it is, and where everything lies in the zip
            guard let at = Fetch.index(zip, pull.size), let about = Fetch.unzip(zip, "theme.json"), var j = (try? JSONSerialization.jsonObject(with: about)) as? [String: Any],
                  j["kind"] as? String == "light", let all = j["entries"] as? [String], all.count > 6, all.allSatisfy({ Theme.valid($0) }) else { return pull.rest() }
            let six = Theme.six(all, Date(), place), starts = at.values.sorted()
            var files = six.enumerated().flatMap { k, i in [("img-\(i).jpg", "img-\(k).jpg"), ("small-\(i).jpg", "small-\(k).jpg")] }
            if j["sun"] != nil { files.append(("sunmask.png", "sunmask.png")) }
            guard files.allSatisfy({ at[$0.0] != nil }) else { return pull.rest() }
            pull.need(files.map { f in let a = at[f.0]!; return a..<(starts.first { $0 > a } ?? pull.size) }) { [self] in
                let fm = FileManager.default, tmp = Store.themes.appendingPathComponent(".get-" + UUID().uuidString), home = Store.themes.appendingPathComponent(item.id)
                defer { try? fm.removeItem(at: tmp); pull.rest() }
                guard (try? fm.createDirectory(at: tmp, withIntermediateDirectories: true)) != nil, Fetch.unzip(zip, files.map { $0.0 }, tmp) else { return }
                for f in files where f.0 != f.1 { guard (try? fm.moveItem(at: tmp.appendingPathComponent(f.0), to: tmp.appendingPathComponent(f.1))) != nil else { return } }
                j["entries"] = six.map { all[$0] }; j["edition"] = 0; j["starter"] = true
                guard let d = try? JSONSerialization.data(withJSONObject: j), (try? d.write(to: tmp.appendingPathComponent("theme.json"))) != nil, Theme.load(tmp) != nil,
                      !fm.fileExists(atPath: home.path), (try? fm.moveItem(at: tmp, to: home)) != nil else { return }
                started()
            }
        }
    }
    /// Where each file starts in the zip, read from the list at its end. Also "": where that list starts.
    static func index(_ zip: URL, _ size: Int64) -> [String: Int64]? {
        guard let h = try? FileHandle(forReadingFrom: zip) else { return nil }; defer { try? h.close() }
        let from = max(0, size - (1 << 20))
        guard (try? h.seek(toOffset: UInt64(from))) != nil, let b = (try? h.readToEnd()).map({ [UInt8]($0) }), b.count > 22 else { return nil }
        let n16 = { (i: Int) in Int(b[i]) | Int(b[i + 1]) << 8 }, n32 = { (i: Int) in n16(i) | n16(i + 2) << 16 }
        guard let end = stride(from: b.count - 22, through: 0, by: -1).first(where: { n32($0) == 0x06054b50 }) else { return nil }
        let start = Int64(n32(end + 16)); var i = Int(start - from), out = ["": start]
        guard start < 0xFFFFFFFF, i >= 0 else { return nil }
        while i + 46 <= end, n32(i) == 0x02014b50 {
            let len = n16(i + 28); guard i + 46 + len <= end else { return nil }
            out[String(decoding: b[(i + 46)..<(i + 46 + len)], as: UTF8.self)] = Int64(n32(i + 42)); i += 46 + len + n16(i + 30) + n16(i + 32)
        }
        return out.count > 1 ? out : nil
    }
    private static func unzip(_ zip: URL, _ names: [String], _ dir: URL) -> Bool {
        let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/bin/unzip"); p.arguments = ["-qq", "-o", "-j", zip.path] + names + ["-d", dir.path]; p.standardError = FileHandle.nullDevice
        guard (try? p.run()) != nil else { return false }; p.waitUntilExit(); return p.terminationStatus == 0
    }
    private static func unzip(_ zip: URL, _ name: String) -> Data? {
        let p = Process(), out = Pipe(); p.executableURL = URL(fileURLWithPath: "/usr/bin/unzip"); p.arguments = ["-p", zip.path, name]; p.standardOutput = out; p.standardError = FileHandle.nullDevice
        guard (try? p.run()) != nil else { return nil }; let d = out.fileHandleForReading.readDataToEndOfFile(); p.waitUntilExit(); return p.terminationStatus == 0 ? d : nil
    }
    func cancel() { pull?.cancel() }
    /// What a download is doing right now, in words.
    static func words(_ got: Int64, _ size: Int64, _ what: String) -> String {
        switch what {
        case "retry": return T.r("No connection, trying again…")
        case "wait": return T.r("Waiting for the one you picked…")
        default: return size > 0 ? T.r("{} of {} MB", "\(Int((Double(got) / 1e6).rounded()))", "\(Int((Double(size) / 1e6).rounded()))") : T.r("Connecting…")
        }
    }
    private func end(_ error: String?) {
        if finished { return }; finished = true; pull = nil
        DispatchQueue.main.async { self.done(error) }
    }
    private func unpack(_ zip: URL) {
        let fm = FileManager.default, tmp = Store.themes.appendingPathComponent(".get-" + UUID().uuidString)
        defer { try? fm.removeItem(at: tmp) }
        do {
            try fm.createDirectory(at: tmp, withIntermediateDirectories: true)
            let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/bin/unzip")
            p.arguments = ["-qq", "-o", "-j", zip.path, "theme.json", "img-*.jpg", "small-*.jpg", "-d", tmp.path]   // only a theme's own files
            try p.run(); p.waitUntilExit()
            if p.terminationStatus == 0 {                         // the sky of a travelling sun; not every landscape has one
                let q = Process(); q.executableURL = URL(fileURLWithPath: "/usr/bin/unzip")
                q.arguments = ["-qq", "-o", "-j", zip.path, "sunmask.png", "-d", tmp.path]; q.standardError = FileHandle.nullDevice
                try q.run(); q.waitUntilExit()
            }
            guard p.terminationStatus == 0, Theme.load(tmp) != nil else { Puller.forget(zip); return end(T.r("The download was damaged. Try again")) }      // next time from the start
            Puller.forget(zip)
            let home = Store.themes.appendingPathComponent(item.id)
            if fm.fileExists(atPath: home.path) { _ = try fm.replaceItemAt(home, withItemAt: tmp) } else { try fm.moveItem(at: tmp, to: home) }
            end(nil)
        } catch { end(T.r("Couldn't save the pictures. Is there enough space on the disk?")) }
    }
}

/// Big downloads: several pieces at a time, carries on where it stopped (also after a restart), and never hangs in silence.
/// Everything happens on one queue, so nothing here needs a lock.
final class Puller: NSObject, URLSessionDataDelegate {
    enum Trouble { case stopped, disk, net }
    private static let piece = 1 << 20, lanes = 5
    private static let quiet = 20.0                       // seconds without a single byte: that connection is dead, start a new one
    private static let giveUp = 180.0                     // seconds without anything at all: say so
    private final class Lane { var session: URLSession!, task: URLSessionDataTask?, i = 0, last = 0, tries = 0, resting = true }
    private let url: URL, path: URL, hold: () -> Bool, step: (Int64, Int64, String) -> Void, done: (Trouble?) -> Void
    private(set) var size = Int64(0)
    /// Called when the size is known: ask for what is wanted first with need(), and end with rest().
    var lead: ((Puller) -> Void)?
    private var only: Set<Int>?, then: (() -> Void)?      // what is wanted before the rest, and what happens when it is here
    private let q = DispatchQueue(label: "dayscape.pull"), ops = OperationQueue()
    private var all: [Lane] = [], got: [Int] = [], taken: [Bool] = [], tag = "", file: Int32 = -1, whole = false
    private var direct: URL?, moved = Date(), trouble = false, held = false, over = false, clock: DispatchSourceTimer?, beat = 0

    init(_ url: URL, _ path: URL, hold: @escaping () -> Bool, step: @escaping (Int64, Int64, String) -> Void, done: @escaping (Trouble?) -> Void) {
        self.url = url; self.path = path; self.hold = hold; self.step = step; self.done = done
        super.init(); ops.underlyingQueue = q; ops.maxConcurrentOperationCount = 1
    }
    private static func note(_ p: URL) -> URL { p.appendingPathExtension("txt") }
    static func forget(_ p: URL) { for f in [p, note(p)] { try? FileManager.default.removeItem(at: f) } }
    /// The bytes already here of a download that was stopped.
    static func soFar(_ p: URL) -> Int64 { (try? String(contentsOf: note(p), encoding: .utf8))?.split(separator: "\n", omittingEmptySubsequences: false).dropFirst(3).reduce(0) { $0 + (Int64($1) ?? 0) } ?? 0 }

    func start() { q.async { self.step(0, 0, "connect"); self.look(0) } }
    func cancel() { q.async { self.end(.stopped) } }
    private func end(_ e: Trouble?) {
        if over { return }; over = true
        clock?.cancel(); all.forEach { $0.session.invalidateAndCancel() }
        if file >= 0 { keep(); close(file); file = -1 }
        done(e)
    }
    private func lane() -> Lane {
        let c = URLSessionConfiguration.ephemeral; c.timeoutIntervalForRequest = Self.quiet; c.urlCache = nil
        let l = Lane(); l.session = URLSession(configuration: c, delegate: self, delegateQueue: ops); all.append(l); return l      // a session each: otherwise they all share one connection
    }
    private func request(_ from: Int64, _ to: Int64) -> URLRequest {
        var r = URLRequest(url: direct ?? url); r.setValue("Dayscape/" + VERSION, forHTTPHeaderField: "User-Agent")
        if to >= 0 { r.setValue("bytes=\(from)-\(to)", forHTTPHeaderField: "Range") }
        return r
    }
    /// Is it worth another try? Calls next after a little while if so.
    private func again(_ tries: Int, _ status: Int, _ next: @escaping () -> Void) {
        if over { return }
        direct = nil; trouble = true
        if (400..<500).contains(status), ![401, 403, 408, 416, 429].contains(status) { return end(.net) }
        if Date().timeIntervalSince(moved) > Self.giveUp { return end(.net) }
        q.asyncAfter(deadline: .now() + min(10, 0.5 * pow(2, Double(min(tries, 5))))) { if !self.over { next() } }
    }
    /// How big is it, and can it be had in pieces?
    private func look(_ tries: Int) {
        let l = all.first ?? lane()
        l.session.dataTask(with: request(0, 0)) { [self] _, resp, _ in
            q.async { [self] in
                if over { return }
                let h = resp as? HTTPURLResponse, code = h?.statusCode ?? 0
                guard let h = h, code == 206, let r = h.value(forHTTPHeaderField: "Content-Range"), let n = Int64(r.split(separator: "/").last ?? ""), n > 0 else {
                    if code == 200 { size = max(0, h?.expectedContentLength ?? 0); whole = true; return begin() }
                    step(0, 0, "retry"); return again(tries, code) { self.look(tries + 1) }
                }
                size = n; tag = h.value(forHTTPHeaderField: "ETag") ?? h.value(forHTTPHeaderField: "Last-Modified") ?? ""; direct = h.url
                begin()
            }
        }.resume()
    }
    private func begin() {
        if whole {                                        // a server (or something in between) that only gives all of it at once
            guard size > 0 else { return end(.net) }
            got = [0]
        } else {
            let n = Int((size + Int64(Self.piece) - 1) / Int64(Self.piece)); got = Array(repeating: 0, count: n)
            let l = ((try? String(contentsOf: Self.note(path), encoding: .utf8)) ?? "").components(separatedBy: "\n"), here = (try? FileManager.default.attributesOfItem(atPath: path.path))?[.size] as? Int64
            if l.count == n + 3, l[0] == url.absoluteString, l[1] == "\(size)", l[2] == tag, here == size { got = l.dropFirst(3).map { Int($0) ?? 0 } }
        }
        file = open(path.path, O_WRONLY | O_CREAT, 0o644)
        guard file >= 0, ftruncate(file, off_t(size)) == 0 else { return end(.disk) }
        taken = got.indices.map { got[$0] == length($0) }; moved = Date(); trouble = false
        let t = DispatchSource.makeTimerSource(queue: q); t.schedule(deadline: .now() + 0.2, repeating: 0.2)
        t.setEventHandler { [weak self] in self?.tick() }; clock = t; t.resume()
        while all.count < (whole ? 1 : Self.lanes) { _ = lane() }
        if whole || lead == nil { go() } else { lead!(self) }
        lead = nil
    }
    /// Fetches these stretches before anything else, and calls next when they are here (off the queue).
    func need(_ spans: [Range<Int64>], _ next: @escaping () -> Void) {
        q.async { [self] in
            if over { return }
            let p = Int64(Self.piece); only = Set(spans.filter { !$0.isEmpty }.flatMap { Array(Int($0.lowerBound / p)...Int((min($0.upperBound, size) - 1) / p)) }); then = next; go()
        }
    }
    func rest() { q.async { [self] in if over { return }; only = nil; then = nil; go() } }
    private func go() { all.forEach(self.next) }
    private func free(_ i: Int) -> Bool { !taken[i] && only?.contains(i) != false }
    private func length(_ i: Int) -> Int { whole ? Int(size) : Int(min(Int64(Self.piece), size - Int64(i) * Int64(Self.piece))) }
    private var here: Int64 { got.reduce(0) { $0 + Int64($1) } }
    private func tick() {
        if over { return }
        let was = held; held = hold()
        if held, !was { for l in all { l.task?.cancel(); l.task = nil } }
        if held { moved = Date() }
        if was, !held { all.filter { !$0.resting }.forEach(ask) }
        let mine = only.map { Array($0) } ?? Array(got.indices)
        step(only == nil ? here : mine.reduce(0) { $0 + Int64(got[$1]) }, only == nil ? size : mine.reduce(0) { $0 + Int64(length($1)) }, held ? "wait" : trouble && Date().timeIntervalSince(moved) > 3 ? "retry" : "load")
        beat += 1; if beat % 5 == 0 { keep() }
    }
    /// What is here so far, so a restart carries on from it.
    private func keep() {
        if whole { return }
        try? ([url.absoluteString, "\(size)", tag] + got.map(String.init)).joined(separator: "\n").write(to: Self.note(path), atomically: true, encoding: .utf8)
    }
    /// The longest stretch nobody is fetching: from its start, or from its middle if somebody is on their way into it.
    private func next(_ l: Lane) {
        var a = 0, b = 0, i = 0
        while i < taken.count {
            if !free(i) { i += 1; continue }
            var j = i + 1; while j < taken.count, free(j), got[j] == 0 { j += 1 }
            if j - i > b - a { a = i; b = j }
            i = j
        }
        if b == a {
            l.resting = true; l.task = nil
            if all.allSatisfy({ $0.resting }) {
                if only != nil { if let t = then { then = nil; DispatchQueue.global(qos: .userInitiated).async(execute: t) } }
                else { step(size, size, "load"); end(nil) }
            }
            return
        }
        if a > 0, taken[a - 1], got[a - 1] < length(a - 1) { a += (b - a) / 2 }
        taken[a] = true; l.resting = false; l.i = a; l.last = b; l.tries = 0; ask(l)
    }
    private func ask(_ l: Lane) {
        if over || held { return }
        if whole { got[0] = 0 }
        let at = Int64(l.i) * Int64(Self.piece) + Int64(got[l.i]), to = Int64(l.last - 1) * Int64(Self.piece) + Int64(length(l.last - 1)) - 1
        let t = l.session.dataTask(with: request(at, whole ? -1 : to)); l.task = t; t.resume()
    }
    private func lane(of t: URLSessionTask) -> Lane? { all.first { $0.task === t } }
    func urlSession(_ s: URLSession, dataTask t: URLSessionDataTask, didReceive r: URLResponse, completionHandler ok: @escaping (URLSession.ResponseDisposition) -> Void) {
        guard !over, let l = lane(of: t) else { return ok(.cancel) }
        let h = r as? HTTPURLResponse, code = h?.statusCode ?? 0, at = Int64(l.i) * Int64(Self.piece) + Int64(got[l.i])
        if whole ? code == 200 : code == 206 && h?.value(forHTTPHeaderField: "Content-Range")?.hasPrefix("bytes \(at)-") == true {
            if !whole { direct = h?.url }
            return ok(.allow)
        }
        ok(.cancel); fail(l, code)
    }
    private func fail(_ l: Lane, _ code: Int) {
        l.task = nil; l.tries += 1
        again(l.tries - 1, code) { if l.task == nil { self.ask(l) } }
    }
    func urlSession(_ s: URLSession, dataTask t: URLSessionDataTask, didReceive data: Data) {
        guard !over, let l = lane(of: t) else { return }
        var d = data[...]
        while !d.isEmpty {
            let k = min(d.count, length(l.i) - got[l.i]); if k <= 0 { break }
            let n = d.prefix(k).withUnsafeBytes { pwrite(file, $0.baseAddress, k, off_t(l.i) * off_t(whole ? 0 : Self.piece) + off_t(got[l.i])) }
            guard n == k else { return end(.disk) }
            got[l.i] += k; d = d.dropFirst(k); moved = Date(); trouble = false; l.tries = 0
            if got[l.i] < length(l.i) { continue }
            if l.i + 1 < l.last, !taken[l.i + 1] { l.i += 1; taken[l.i] = true; continue }
            l.task = nil; t.cancel(); return next(l)
        }
    }
    func urlSession(_ s: URLSession, task t: URLSessionTask, didCompleteWithError error: Error?) {
        if !over, let l = lane(of: t) { fail(l, 0) }                    // not all of the stretch came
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
    /// A finished picture, cut for the screen, with the sun in it where the mask lets the sky through.
    static func sun(_ a: URL, _ entry: String, _ place: [Double], _ mask: URL, _ dst: URL) -> Bool {
        if FileManager.default.fileExists(atPath: dst.path) { return true }
        return autoreleasepool {
            let open = { (u: URL) -> CGImage? in CGImageSourceCreateWithURL(u as CFURL, nil).flatMap { CGImageSourceCreateImageAtIndex($0, 0, [kCGImageSourceShouldCache: false] as CFDictionary) } }
            let rgb = CGColorSpaceCreateDeviceRGB(), gray = CGColorSpaceCreateDeviceGray()
            guard let l = SunArt.look(entry, place), let x = open(a), let m = open(mask),
                  let c = CGContext(data: nil, width: x.width, height: x.height, bitsPerComponent: 8, bytesPerRow: 0,
                                    space: x.colorSpace?.model == .rgb ? x.colorSpace! : rgb, bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue),
                  let sky = CGContext(data: nil, width: x.width, height: x.height, bitsPerComponent: 8, bytesPerRow: x.width, space: gray, bitmapInfo: CGImageAlphaInfo.none.rawValue) else { return false }
            let W = CGFloat(x.width), H = CGFloat(x.height), all = CGRect(x: 0, y: 0, width: W, height: H)
            c.draw(x, in: all)
            // the whole picture lies centred around the cut one
            let k = max(W / CGFloat(m.width), H / CGFloat(m.height)), box = CGRect(x: (W - CGFloat(m.width) * k) / 2, y: (H - CGFloat(m.height) * k) / 2, width: CGFloat(m.width) * k, height: CGFloat(m.height) * k)
            sky.draw(m, in: box)
            guard let open = sky.makeImage() else { return false }
            let r = CGFloat(l.r) * box.width, mid = CGPoint(x: box.minX + CGFloat(l.x) * box.width, y: H - (box.minY + CGFloat(l.y) * box.height))
            let glow = { (alpha: Double) in
                let at: [CGFloat] = [0, 0.15, 0.4, 0.65, 1], fall: [Double] = [1, 0.93, 0.48, 0.17, 0]
                let colors = fall.map { CGColor(colorSpace: rgb, components: l.glow.map { CGFloat($0) } + [CGFloat($0 * alpha)])! }
                c.setBlendMode(.screen)
                if let g = CGGradient(colorsSpace: rgb, colors: colors as CFArray, locations: at) { c.drawRadialGradient(g, startCenter: mid, startRadius: 0, endCenter: mid, endRadius: 5.8 * r, options: []) }
            }
            glow(l.strength * 0.8 * 0.22)                                   // a little of the light reaches the land too
            c.saveGState(); c.clip(to: all, mask: open)
            glow(l.strength * 0.8 * 0.78)
            let hid = SunArt.hiding(l, mask)                                // rays while it slips behind a mountain or a roof
            if hid > 0.02, let rays = SunArt.rays {
                let to = CGRect(x: mid.x - 10 * r, y: mid.y - 10 * r, width: 20 * r, height: 20 * r)
                c.saveGState(); c.clip(to: to, mask: rays.mask); c.setBlendMode(.screen)
                c.setFillColor(CGColor(colorSpace: rgb, components: l.disc.map { CGFloat($0) } + [CGFloat(0.15 * hid)])!); c.fill(to); c.restoreGState()
            }
            c.setBlendMode(.lighten); c.setFillColor(CGColor(colorSpace: rgb, components: l.disc.map { CGFloat($0) } + [CGFloat(l.solid)])!)
            c.fillEllipse(in: CGRect(x: mid.x - r, y: mid.y - r, width: 2 * r, height: 2 * r))
            c.restoreGState()
            return c.makeImage().map { jpg($0, dst, 0.93) } ?? false
        }
    }
    /// A finished picture with the moon in it.
    static func moon(_ a: URL, _ code: Int, _ place: [Double], _ dst: URL) -> Bool {
        if FileManager.default.fileExists(atPath: dst.path) { return true }
        return autoreleasepool {
            guard let s = CGImageSourceCreateWithURL(a as CFURL, nil), let x = CGImageSourceCreateImageAtIndex(s, 0, [kCGImageSourceShouldCache: false] as CFDictionary),
                  let c = CGContext(data: nil, width: x.width, height: x.height, bitsPerComponent: 8, bytesPerRow: 0,
                                    space: x.colorSpace?.model == .rgb ? x.colorSpace! : CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else { return false }
            let size = CGSize(width: x.width, height: x.height); c.draw(x, in: CGRect(origin: .zero, size: size))
            if Moon.dark(code) > 0, let d = c.data {
                let p = d.assumingMemoryBound(to: UInt8.self), row = c.bytesPerRow, w = x.width
                Moon.shade(Moon.dark(code)).withUnsafeBufferPointer { l in
                    for y in 0..<x.height { var o = y * row; for _ in 0..<w { p[o] = l[Int(p[o])]; p[o + 1] = l[Int(p[o + 1])]; p[o + 2] = l[Int(p[o + 2])]; o += 4 } }
                }
            }
            if code % 9 > 0, let p = Moon.spot(place, size, code) {
                let w = Moon.water(code, place, size); c.setFillColor(CGColor(colorSpace: CGColorSpaceCreateDeviceRGB(), components: Moon.shine(code).map { CGFloat($0) } + [CGFloat(w.strength)])!)
                for s in w.shapes { c.addLines(between: s.map { CGPoint(x: $0.x, y: size.height - $0.y) }); c.closePath(); c.fillPath() }
                if !Moon.isDay(code) { Moon.calm(c, p.x, p.y, p.r, Double(x.height), Double(code % 9) / 8) }
                Moon.draw(c, code, p.x, Double(x.height) - p.y, p.r, Double(code % 9) / 8) }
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

/// macOS swaps wallpapers in a blink, and it keeps a copy (17 MB on a MacBook) of every single picture it has ever been given.
/// So Dayscape shows its picture on a thin window between the wallpaper and the icons, where it can fade. A still window costs
/// no power. The real wallpaper underneath, seen on the lock screen, only gets a few small pictures: always the same files.
enum Veil {
    static var on: [String: (win: NSWindow, url: URL)] = [:]
    static let time = 0.9
    static func open(_ u: URL) -> CGImage? {
        CGImageSourceCreateWithURL(u as CFURL, nil).flatMap { CGImageSourceCreateImageAtIndex($0, 0, [kCGImageSourceShouldCacheImmediately: true] as CFDictionary) }
    }
    /// Screens that were moved, or are gone.
    static func follow() {
        let now = Dictionary(NSScreen.screens.map { ($0.key, $0.frame) }, uniquingKeysWith: { a, _ in a })
        for (k, v) in on { if let f = now[k] { if v.win.frame != f { v.win.setFrame(f, display: true) } } else { off(k) } }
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
        }
        let a = CABasicAnimation(keyPath: "opacity"); a.fromValue = 0; a.toValue = 1; a.duration = time; a.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut)
        l.opacity = 1; l.add(a, forKey: "in")
        CATransaction.commit()
    }
}

/// The picture before you log in. macOS saves it itself every time the wallpaper changes, but now and then it gets stuck at login
/// ("still waiting for initial response from the export daemon") and saves nothing for the rest of the day: then you meet
/// yesterday afternoon in the middle of the night. A restart of its wallpaper service helps, and can't be seen behind Dayscape's own picture.
enum LoginPicture {
    static var folder = ProcessInfo.processInfo.environment["DAYSCAPE_LOGIN"] ?? "/private/var/db/Wallpapers"
    static var help: () -> Void = { let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/bin/killall"); p.arguments = ["WallpaperAgent"]; try? p.run() }
    private static var last = Date.distantPast
    private static func has(_ o: Any, _ name: Data) -> Bool {
        if let d = o as? Data { return d.range(of: name) != nil }
        if let l = o as? [Any] { return l.contains { has($0, name) } }
        return (o as? [String: Any])?.values.contains { has($0, name) } ?? false
    }
    /// Has macOS saved this picture? nil = there is nothing to compare with.
    static func saved(_ picture: URL, _ user: String) -> Bool? {
        guard let d = FileManager.default.contents(atPath: "\(folder)/\(user)/Metadata.plist"), let o = try? PropertyListSerialization.propertyList(from: d, format: nil) else { return nil }
        return has(o, Data(picture.lastPathComponent.utf8))
    }
    static let user: String = {
        var id = [UInt8](repeating: 0, count: 16)
        return mbr_uid_to_uuid(getuid(), &id) == 0 ? NSUUID(uuidBytes: id).uuidString : ""
    }()
    @discardableResult
    static func check(_ picture: URL, _ now: Date = Date()) -> Bool {
        guard now.timeIntervalSince(last) > 1800, saved(picture, user) == false else { return false }
        last = now; help(); return true
    }
}

/// Changes the wallpaper and then sleeps until the next picture is due. Nothing runs in between.
final class Engine {
    var config: () -> Config, theme: (String) -> Theme?, remember: ([String: String]) -> Void
    var newDay: (Int) -> Void = { _ in }      // pick today's landscape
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
    /// Is the picture this screen should have the one that is there?
    func settled(_ key: String) -> Bool { shown[key] != nil && Veil.on[key]?.url == shown[key] }
    static func themeID(_ c: Config, _ screen: String) -> String? { c.same ? c.theme : c.screens[screen] ?? c.theme }

    /// What a landscape shows at a time: one picture, or some steps on the way to the next one.
    struct Look: Equatable { var a: Int, b: Int, step: Int, of: Int, moon = 0 }
    /// 'sky' gives the moon's look so many seconds into the day.
    static func look(_ t: Theme, _ ms: [(at: Double, pic: Int)], _ at: Double, _ slow: Double, _ sky: ((Double) -> Int)? = nil) -> Look {
        let q = t.blend(ms, at.truncatingRemainder(dividingBy: 86400), slow), moon = t.moon.isEmpty ? 0 : sky?(at) ?? 0
        var l = plain(t, q, slow); l.moon = moon; return l
    }
    private static func plain(_ t: Theme, _ q: (a: Int, b: Int, f: Double, long: Double), _ slow: Double) -> Look {
        let n = q.long <= 0 ? 1 : t.light ? 4 : max(4, Int(q.long / (slow >= 3600 ? 120 : 60))), k = Int((q.f * Double(n)).rounded())
        return k == 0 ? Look(a: q.a, b: q.a, step: 0, of: 1) : k >= n ? Look(a: q.b, b: q.b, step: 0, of: 1) : Look(a: q.a, b: q.b, step: k, of: n)
    }
    /// The look now, and how many seconds until it changes (an hour at most).
    static func lookNow(_ t: Theme, _ ms: [(at: Double, pic: Int)], _ sec: Double, _ slow: Double, _ sky: ((Double) -> Int)? = nil) -> (look: Look, left: Double) {
        let now = look(t, ms, sec, slow, sky)
        for d in stride(from: 10.0, to: 3600, by: 10) where look(t, ms, sec + d, slow, sky) != now { return (now, d) }
        return (now, 3600)
    }

    /// Is a game or a film filling a screen right now? Then the pictures can wait.
    static func fullScreen() -> Bool {
        guard let app = NSWorkspace.shared.frontmostApplication, app.processIdentifier != getpid(), app.bundleIdentifier != "com.apple.finder",
              let all = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] else { return false }
        let sizes = NSScreen.screens.map { CGSize(width: $0.frame.width, height: $0.frame.height - $0.safeAreaInsets.top) }
        for w in all where w[kCGWindowOwnerPID as String] as? pid_t == app.processIdentifier {
            guard let b = w[kCGWindowBounds as String] as? NSDictionary, let r = CGRect(dictionaryRepresentation: b) else { continue }
            if sizes.contains(where: { r.width >= $0.width && r.height >= $0.height }) { return true }
        }
        return false
    }
    /// The next picture, but never in the middle of a game: then it looks again in a minute.
    private func calmly() {
        guard Self.fullScreen() else { update(); return }
        let t = Timer(timeInterval: 60, repeats: false) { [weak self] _ in self?.calmly() }
        t.tolerance = 10; RunLoop.main.add(t, forMode: .common); timer = t
    }
    func update() {
        timer?.invalidate(); timer = nil
        let now = Date(), day0 = Calendar.current.startOfDay(for: now), sec = now.timeIntervalSince(day0)
        if config().on, config().shuffle == true, let d = Calendar.current.ordinality(of: .day, in: .era, for: now), config().day != d { newDay(d) }
        let c = config(); guard c.on, let place = c.place else { return }
        var next = 3600.0, before = c.before, cache: [String: (look: Look, left: Double)] = [:]
        next = min(next, max(1, (Calendar.current.date(byAdding: .day, value: 1, to: day0) ?? now).timeIntervalSince(now)))
        var has: [(key: String, frame: CGRect, theme: String)] = []
        for s in NSScreen.screens where !(c.alone ?? []).contains(s.key) && c.moon(on: s.key) {
            guard let id = Self.themeID(c, s.key), let t = theme(id), !t.moon.isEmpty, { $0 == nil || $0!.theme != id || $0!.moon != nil }((c.held ?? [:])[c.same ? "*" : s.key]) else { continue }
            has.append((key: s.key, frame: s.frame, theme: id))
        }
        let shares = Moon.shares(has)
        Veil.follow()
        for s in NSScreen.screens {
            if (c.alone ?? []).contains(s.key) { giveBack(c, s); continue }
            guard let id = Self.themeID(c, s.key), let t = theme(id) else { continue }
            let hit: (look: Look, left: Double)
            if let h = (c.held ?? [:])[c.same ? "*" : s.key], h.theme == id, (0..<t.count).contains(h.pic) { var l = Look(a: h.pic, b: h.pic, step: 0, of: 1); if c.moon(on: s.key), !t.moon.isEmpty { l.moon = Moon.share(h.moon ?? 0, shares[s.key]) }; hit = (l, 3600) }
            else { let moon = c.moon(on: s.key), part = shares[s.key], k = id + (moon ? "" : " -") + (part.map { " \($0.k)/\($0.of)" } ?? ""); hit = cache[k] ?? Self.lookNow(t, t.moments(day0, place.lat, place.lon), sec, c.slow) { moon ? Moon.share(Moon.code(day0, $0, place.lat, place.lon), part) : 0 }; cache[k] = hit }
            let have = NSWorkspace.shared.desktopImageURL(for: s)
            if let h = have, before[s.key] == nil, !h.path.hasPrefix(Store.dir.path) { before[s.key] = h.path }
            var px = s.convertRectToBacking(NSRect(origin: .zero, size: s.frame.size)).size
            if let h = c.size, h != 0, px.height > 0 { let k = h < 0 ? 8 : CGFloat(h) / px.height; px = CGSize(width: (px.width * k).rounded(), height: (px.height * k).rounded()) }
            let shine = c.sun(on: s.key) && !t.sun.isEmpty
            let l = hit.look, tail = "\(shine ? "sun-" : "")\(Int(px.width))x\(Int(px.height)).jpg", name = { (p: Int) in "\(t.id)-\(t.stamp)-\(p)-\(tail)" }
            let a = Fit.dir.appendingPathComponent(name(l.a)), b = Fit.dir.appendingPathComponent(name(l.b))
            let bare = l.step == 0 ? a : Fit.dir.appendingPathComponent("\(t.id)-\(t.stamp)-\(l.a)-\(l.b)-\(l.step)of\(l.of)-\(tail)"), key = s.key
            let url = l.moon == 0 ? bare : bare.deletingPathExtension().appendingPathExtension("m\(l.moon).jpg")
            // what macOS itself gets: every fourth picture of a landscape with many, at most 1920 wide
            let near = l.step * 2 > l.of ? l.b : l.a, few = t.count > 48 ? near / 4 * 4 : near, k = min(1, 1920 / max(1, px.width))
            let small = CGSize(width: (px.width * k).rounded(), height: (px.height * k).rounded())
            let base = Fit.dir.appendingPathComponent("\(t.id)-\(t.stamp)-\(few)-lock-\(shine ? "sun-" : "")\(Int(small.width))x\(Int(small.height)).jpg")
            // the sun goes into the pictures one by one, before they are mixed; the plain ones are kept for the next step
            let plain = { (u: URL) -> URL in u.appendingPathExtension("plain.jpg") }
            let fit = { (p: Int, u: URL, size: CGSize) -> Bool in
                if !shine || !t.shines(p) { return Fit.make(t.image(p), u, size) }
                return FileManager.default.fileExists(atPath: u.path) || (Fit.make(t.image(p), plain(u), size) && Fit.sun(plain(u), t.entries[p], t.sun, t.mask, u))
            }
            shown[key] = url; parts[key] = [a, b, bare, url, base] + (shine ? [plain(a), plain(b), plain(base)] : [])
            if Veil.on[key]?.url != url || have != base {
                work.async { [weak self] in
                    guard fit(l.a, a, px), l.step == 0 || (fit(l.b, b, px) && Fit.mix(a, b, Double(l.step) / Double(l.of), bare)), l.moon == 0 || Fit.moon(bare, l.moon, t.moon, url), fit(few, base, small) else { return }
                    let im = Veil.open(url)
                    DispatchQueue.main.async {
                        let ok = { [weak self] () -> NSScreen? in
                            guard let self = self, self.shown[key] == url, self.config().on, !(self.config().alone ?? []).contains(key) else { return nil }
                            return NSScreen.screens.first { $0.key == key }
                        }
                        guard let s = ok() else { return }
                        let set = {
                            guard let s = ok(), NSWorkspace.shared.desktopImageURL(for: s) != base else { return }
                            // the same name and the same date every day: then macOS uses the copy it already has
                            try? FileManager.default.setAttributes([.modificationDate: Date(timeIntervalSince1970: 1_700_000_000)], ofItemAtPath: base.path)
                            try? NSWorkspace.shared.setDesktopImageURL(base, for: s, options: [.imageScaling: NSImageScaling.scaleProportionallyUpOrDown.rawValue, .allowClipping: true])
                        }
                        if Veil.on[key]?.url == url { set() } else { Veil.show(url, im, s, set) }
                    }
                }
            }
            next = min(next, hit.left)
        }
        if before != c.before { remember(before) }
        // the screen with the menu bar is the one macOS saves for the login; it needs up to a minute to do so
        if let k = NSScreen.screens.first?.key, let base = parts[k]?.last {
            DispatchQueue.main.asyncAfter(deadline: .now() + 90) { [weak self] in
                guard let self = self, self.config().on, self.parts[k]?.last == base, let s = NSScreen.screens.first, s.key == k,
                      NSWorkspace.shared.desktopImageURL(for: s) == base else { return }
                self.work.async { LoginPicture.check(base) }
            }
        }
        let keep = Set(parts.values.joined().map { $0.lastPathComponent })
        DispatchQueue.main.asyncAfter(deadline: .now() + 60) { [weak self] in      // the picture before may still be fading out
            guard let self = self, Set(self.parts.values.joined().map { $0.lastPathComponent }) == keep else { return }
            self.work.async { Fit.clean(keep) }
        }
        let t = Timer(timeInterval: max(5, next + 1), repeats: false) { [weak self] _ in self?.calmly() }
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
        for k in Array(Veil.on.keys) { Veil.off(k) }
        for s in NSScreen.screens where !(c.alone ?? []).contains(s.key) {
            if let p = c.before[s.key], FileManager.default.fileExists(atPath: p) { try? NSWorkspace.shared.setDesktopImageURL(URL(fileURLWithPath: p), for: s, options: [:]) }
        }
    }
}
