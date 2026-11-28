import AppKit

// Draws Cumba's icons for Windows on a Mac:
//   - tray-dark.ico / tray-light.ico: the bold mark (the Mac menu bar glyph) in white for a
//     dark taskbar and in black for a light one, at the tray sizes of 100-200 % scale; the
//     -paused versions are dimmed, as the Mac's menu bar icon is while Cumba is paused.
//   - app.ico: the Mac app icon (docs/icon.png in the Mac repo), resized.
// The mark's geometry is the Mac app's (scripts/make-icon.swift, Mark.bold); nothing is
// redrawn by hand.
//
//   xcrun swift tools/make-icons.swift <mac-repo> <out-dir>
guard CommandLine.arguments.count == 3 else {
  print("usage: make-icons.swift <mac-repo> <out-dir>")
  exit(1)
}
let macRepo = URL(fileURLWithPath: CommandLine.arguments[1])
let outDir = URL(fileURLWithPath: CommandLine.arguments[2])

/// The mark's outline in a design box 513 units wide, y pointing down (Mac: Mark.bold).
enum Mark {
  typealias Corner = (x: CGFloat, y: CGFloat, radius: CGFloat)
  static let width: CGFloat = 513
  static let height: CGFloat = 276
  static let bar: [Corner] = [
    (0, 0, 26), (513, 0, 26), (513, 100, 26), (384.5, 100, 16), (340.5, 156, 18),
    (172.5, 156, 18), (128.5, 100, 16), (0, 100, 26),
  ]
  static let bracket: [Corner] = [(30, 138, 6), (104, 138, 6), (190, 276, 6), (116, 276, 6)]

  static func path(in rect: NSRect) -> NSBezierPath {
    let scale = rect.width / width
    func point(_ x: CGFloat, _ y: CGFloat) -> NSPoint {
      NSPoint(x: rect.minX + x * scale, y: rect.maxY - y * scale)
    }
    let mirrored = bracket.reversed().map { (width - $0.x, $0.y, $0.radius) }
    let path = NSBezierPath()
    for corners in [bar, bracket, mirrored] {
      let last = corners[corners.count - 1]
      let first = corners[0]
      path.move(to: point((last.x + first.x) / 2, (last.y + first.y) / 2))
      for (index, corner) in corners.enumerated() {
        let next = corners[(index + 1) % corners.count]
        path.appendArc(
          from: point(corner.x, corner.y), to: point(next.x, next.y), radius: corner.radius * scale)
      }
      path.close()
    }
    return path
  }
}

func bitmap(_ size: Int) -> NSBitmapImageRep {
  guard
    let rep = NSBitmapImageRep(
      bitmapDataPlanes: nil, pixelsWide: size, pixelsHigh: size, bitsPerSample: 8,
      samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB,
      bytesPerRow: 0, bitsPerPixel: 0)
  else { fatalError("Could not create a \(size) px bitmap") }
  return rep
}

func png(_ rep: NSBitmapImageRep) -> Data {
  guard let data = rep.representation(using: .png, properties: [:]) else {
    fatalError("Could not encode a PNG")
  }
  return data
}

/// An .ico file with PNG entries (Windows Vista and later read them at every size).
func ico(_ images: [(size: Int, png: Data)]) -> Data {
  var data = Data()
  func u16(_ v: Int) { data.append(contentsOf: [UInt8(v & 0xFF), UInt8(v >> 8 & 0xFF)]) }
  func u32(_ v: Int) { u16(v & 0xFFFF); u16(v >> 16 & 0xFFFF) }
  u16(0); u16(1); u16(images.count)
  var offset = 6 + 16 * images.count
  for image in images {
    data.append(UInt8(image.size >= 256 ? 0 : image.size))
    data.append(UInt8(image.size >= 256 ? 0 : image.size))
    data.append(0); data.append(0)
    u16(1); u16(32)
    u32(image.png.count); u32(offset)
    offset += image.png.count
  }
  for image in images { data.append(image.png) }
  return data
}

/// The mark centered on a square, 21/22 of its width as on the Mac's menu bar canvas.
func tray(size: Int, color: NSColor) -> Data {
  let rep = bitmap(size)
  NSGraphicsContext.saveGraphicsState()
  NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
  let width = CGFloat(size) * 21 / 22
  let height = Mark.height * width / Mark.width
  color.setFill()
  Mark.path(
    in: NSRect(
      x: (CGFloat(size) - width) / 2, y: (CGFloat(size) - height) / 2, width: width,
      height: height)
  ).fill()
  NSGraphicsContext.restoreGraphicsState()
  return png(rep)
}

let traySizes = [16, 20, 24, 32, 40, 48]
for (name, color) in [
  ("tray-dark.ico", NSColor.white), ("tray-light.ico", NSColor.black),
  ("tray-dark-paused.ico", NSColor.white.withAlphaComponent(0.4)),
  ("tray-light-paused.ico", NSColor.black.withAlphaComponent(0.4)),
] {
  let images = traySizes.map { (size: $0, png: tray(size: $0, color: color)) }
  try ico(images).write(to: outDir.appendingPathComponent(name))
}

guard let master = NSImage(contentsOf: macRepo.appendingPathComponent("docs/icon.png")) else {
  fatalError("docs/icon.png not found in the Mac repo")
}
let appImages = [16, 20, 24, 32, 40, 48, 64, 256].map { size -> (size: Int, png: Data) in
  let rep = bitmap(size)
  NSGraphicsContext.saveGraphicsState()
  NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
  NSGraphicsContext.current?.imageInterpolation = .high
  master.draw(in: NSRect(x: 0, y: 0, width: size, height: size))
  NSGraphicsContext.restoreGraphicsState()
  return (size, png(rep))
}
try ico(appImages).write(to: outDir.appendingPathComponent("app.ico"))
print("wrote the tray icons and app.ico")
