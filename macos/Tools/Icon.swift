import AppKit

let image = NSImage(size: NSSize(width: 1024, height: 1024))
image.lockFocus()
let frame = NSRect(x: 90, y: 90, width: 844, height: 844)
let bg = NSBezierPath(roundedRect: frame, xRadius: 194, yRadius: 194)
NSGraphicsContext.saveGraphicsState()
let shadow = NSShadow()
shadow.shadowColor = NSColor.black.withAlphaComponent(0.28)
shadow.shadowBlurRadius = 15
shadow.shadowOffset = NSSize(width: 0, height: -12)
shadow.set()
NSColor.black.setFill()
bg.fill()
NSGraphicsContext.restoreGraphicsState()
NSGradient(
    starting: NSColor(srgbRed: 0.30, green: 0.27, blue: 0.42, alpha: 1),
    ending: NSColor(srgbRed: 0.10, green: 0.09, blue: 0.16, alpha: 1))!.draw(in: bg, angle: -65)
NSColor.white.withAlphaComponent(0.18).setStroke()
bg.lineWidth = 3
bg.stroke()
let heights: [CGFloat] = [112, 248, 426, 215, 348, 168, 98]
for (idx, h) in heights.enumerated() {
    let x: CGFloat = 230 + CGFloat(idx) * 84
    let bar = NSBezierPath(
        roundedRect: NSRect(x: x, y: 520 - h / 2, width: 60, height: h), xRadius: 30, yRadius: 30)
    NSGradient(
        starting: NSColor(srgbRed: 0.65, green: 0.52, blue: 0.94, alpha: 1),
        ending: NSColor(srgbRed: 0.92, green: 0.88, blue: 1, alpha: 1))!.draw(in: bar, angle: 90)
}
NSColor(srgbRed: 0.67, green: 0.97, blue: 0.81, alpha: 1).setFill()
NSBezierPath(ovalIn: NSRect(x: 724, y: 296, width: 80, height: 80)).fill()
image.unlockFocus()
let rep = NSBitmapImageRep(data: image.tiffRepresentation!)!
try rep.representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: "icon.png"))
