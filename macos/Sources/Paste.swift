import AppKit

enum Clipboard {
    enum Outcome { case copied, changed, unavailable }
    // Inspect only the sequence number. Never read the user's clipboard contents.
    static func copy(_ text: String, ifUnchanged since: Int? = nil, to board: NSPasteboard = .general)
        -> Outcome
    {
        guard text.rangeOfCharacter(from: .alphanumerics) != nil else { return .unavailable }
        let item = NSPasteboardItem()
        guard item.setString(text, forType: .string) else { return .unavailable }
        if let since, board.changeCount != since { return .changed }
        board.prepareForNewContents(with: .currentHostOnly)
        return board.writeObjects([item]) ? .copied : .unavailable
    }
}
