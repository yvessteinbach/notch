// Run from the repository root on macOS with swift scripts/branding.swift.
import AppKit

let logo = NSImage(contentsOfFile: "assets/notch.svg")!
let directory = "dist/installer/Notch.iconset"
try FileManager.default.createDirectory(atPath: directory, withIntermediateDirectories: true)
func png(_ n: Int, inset: Int = 0) throws -> Data {
  let canvas = NSBitmapImageRep(
    bitmapDataPlanes: nil, pixelsWide: n, pixelsHigh: n, bitsPerSample: 8, samplesPerPixel: 4,
    hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
  NSGraphicsContext.saveGraphicsState()
  NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: canvas)
  let frame = NSRect(x: inset, y: inset, width: n - 2 * inset, height: n - 2 * inset)
  logo.draw(in: frame)
  NSGraphicsContext.restoreGraphicsState()
  return canvas.representation(using: .png, properties: [:])!
}
for n in [16, 32, 128, 256, 512] {
  for scale in [1, 2] {
    let name = "icon_\(n)x\(n)" + (scale == 2 ? "@2x" : "") + ".png"
    try png(n * scale, inset: n * scale / 10).write(
      to: URL(fileURLWithPath: directory + "/" + name))
  }
}
try png(256).write(to: URL(fileURLWithPath: "docs/icon.png"))
let sizes = [256, 128, 64, 48, 32, 24, 20, 16]
var ico = Data([0, 0, 1, 0, UInt8(sizes.count), 0])
var body = Data()
func appendInt(_ number: Int) {
  var value = UInt32(number).littleEndian
  ico.append(Data(bytes: &value, count: 4))
}
for n in sizes {
  let bytes = try png(n, inset: n / 16)
  let b = UInt8(n % 256)
  ico.append(contentsOf: [b, b, 0, 0, 1, 0, 32, 0])
  appendInt(bytes.count)
  appendInt(6 + 16 * sizes.count + body.count)
  body.append(bytes)
}
try (ico + body).write(to: URL(fileURLWithPath: "assets/notch.ico"))

let iconutil = Process()
iconutil.executableURL = URL(fileURLWithPath: "/usr/bin/iconutil")
iconutil.arguments = ["-c", "icns", directory, "-o", "assets/installer/Notch.icns"]
try iconutil.run()
iconutil.waitUntilExit()
guard iconutil.terminationStatus == 0 else { exit(1) }

let ice = NSColor(srgbRed: 166 / 255, green: 205 / 255, blue: 234 / 255, alpha: 1)
let ink = NSColor(srgbRed: 0.08, green: 0.08, blue: 0.095, alpha: 1)
func pill(
  _ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ h: CGFloat, _ radius: CGFloat, _ color: NSColor
) {
  color.setFill()
  NSBezierPath(
    roundedRect: NSRect(x: x, y: y, width: w, height: h), xRadius: radius, yRadius: radius
  ).fill()
}
func art(
  _ name: String, _ w: Int, _ h: Int, _ scale: Int, _ format: NSBitmapImageRep.FileType,
  _ draw: () -> Void
) throws {
  let bitmap = NSBitmapImageRep(
    bitmapDataPlanes: nil, pixelsWide: w * scale, pixelsHigh: h * scale, bitsPerSample: 8,
    samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0,
    bitsPerPixel: 0)!
  NSGraphicsContext.saveGraphicsState()
  NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: bitmap)
  let transform = NSAffineTransform()
  transform.scale(by: CGFloat(scale))
  transform.concat()
  draw()
  NSGraphicsContext.restoreGraphicsState()
  try bitmap.representation(using: format, properties: [:])!.write(
    to: URL(fileURLWithPath: "assets/installer/" + name))
}
for scale in [1, 2] {
  try art(scale == 1 ? "install.png" : "install@2x.png", 600, 360, scale, .png) {
    pill(0, 0, 600, 360, 0, NSColor(srgbRed: 0.94, green: 0.965, blue: 0.985, alpha: 1))
    pill(240, 335, 120, 54, 18, ink)
    logo.draw(in: NSRect(x: 292, y: 340, width: 16, height: 16))
    func label(
      _ text: String, _ top: CGFloat, _ size: CGFloat, _ weight: NSFont.Weight, _ color: NSColor
    ) {
      let a: [NSAttributedString.Key: Any] = [
        .font: NSFont.systemFont(ofSize: size, weight: weight), .foregroundColor: color,
      ]
      let s = text.size(withAttributes: a)
      text.draw(at: NSPoint(x: (600 - s.width) / 2, y: 360 - top - s.height), withAttributes: a)
    }
    label("Install Notch", 49, 29, .bold, ink)
    label(
      "Drag Notch to Applications to install.", 94, 15, .regular, NSColor(white: 0.32, alpha: 1))
    pill(278, 122, 44, 44, 22, ice)
    let p = NSBezierPath()
    p.lineWidth = 2.6
    p.lineCapStyle = .round
    p.lineJoinStyle = .round
    p.move(to: NSPoint(x: 291, y: 144))
    p.line(to: NSPoint(x: 309, y: 144))
    p.move(to: NSPoint(x: 302, y: 151))
    p.line(to: NSPoint(x: 309, y: 144))
    p.line(to: NSPoint(x: 302, y: 137))
    ink.setStroke()
    p.stroke()
  }
}
try art("welcome.bmp", 164, 314, 1, .bmp) {
  pill(0, 0, 164, 314, 0, ink)
  for i in (1...8).reversed() {
    let s = CGFloat(i) * 13
    NSColor(white: 0.23, alpha: 1).setStroke()
    NSBezierPath(
      roundedRect: NSRect(x: 47 - s, y: 122 - s, width: 70 + 2 * s, height: 70 + 2 * s),
      xRadius: 17 + s, yRadius: 17 + s
    ).stroke()
  }
  logo.draw(in: NSRect(x: 47, y: 122, width: 70, height: 70))
}
// NSIS needs a bottom-up, 24-bit Windows bitmap. AppKit exports a 32-bit V5 header.
let file = URL(fileURLWithPath: "assets/installer/welcome.bmp")
let raw = try Data(contentsOf: file)
precondition(raw.count == 138 + 164 * 314 * 4)
var bmp = Data([66, 77])
func word(_ v: UInt32) {
  var n = v.littleEndian
  bmp.append(Data(bytes: &n, count: 4))
}
word(154542)
word(0)
word(54)
word(40)
word(164)
word(314)
word(0x0018_0001)
word(0)
word(154488)
word(2835)
word(2835)
word(0)
word(0)
for y in (0..<314).reversed() {
  for x in 0..<164 {
    let addr = 138 + 4 * (y * 164 + x)
    bmp.append(raw[addr..<addr + 3])
  }
}
try bmp.write(to: file)
