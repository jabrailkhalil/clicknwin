import Foundation

/// Finder owns the combined Trash across mounted volumes. Only request its
/// metadata on user action. Names and URLs must stay out of activity history.
struct TrashSnapshot: Equatable, Sendable {
    let locations: [String]
    let size: Int64?

    static let open = "tell application \"Finder\"\nactivate\nopen trash\nend tell"
    static let empty = "tell application \"Finder\" to empty trash"
    static let list = """
    tell application "Finder"
        set fileURLs to URL of every item of trash
        set itemCount to count of fileURLs
        set totalBytes to "-"
        if itemCount is 0 then
            set totalBytes to "0"
        else
            try
                with timeout of 5 seconds
                    set amount to size of trash
                    if amount is not missing value then set totalBytes to (amount as text)
                end timeout
            end try
        end if
    end tell
    set AppleScript's text item delimiters to linefeed
    return (itemCount as text) & tab & totalBytes & linefeed & (fileURLs as text)
    """

    static var error: ToolError {
        ToolError(tr("Не удалось проверить Корзину. Открой её в Finder и проверь доступ в разделе «Автоматизация».",
                     "Could not verify Trash. Open it in Finder and check Automation permission."))
    }

    init(_ text: String) throws {
        let lines = text.split(whereSeparator: \.isNewline)
        let header = lines.first?.split(separator: "\t") ?? []
        guard header.count == 2, let count = Int(header[0]), count >= 0, count == lines.count - 1 else { throw Self.error }
        let bytes = Int64(header[1])
        size = bytes.flatMap { $0 >= 0 && (count > 0 || $0 == 0) ? $0 : nil }
        var unique = Set<String>()
        for line in lines.dropFirst() {
            guard line.hasPrefix("file:"), let url = URL(string: String(line)), ToolFile.local(url),
                  url.path != "/", !url.path.isEmpty, unique.insert(url.absoluteString).inserted else { throw Self.error }
        }
        locations = unique.sorted()
    }

    static func read() async throws -> Self {
        let output = try await MacCommand.run("/usr/bin/osascript", ["-e",list], timeout: 40, limit: 8_000_000)
        guard output.status == 0 else { throw error }
        return try Self(output.text)
    }

    func verifiedEmpty() async throws -> Self {
        try await verifiedEmpty(read: Self.read) {
            let output = try await MacCommand.run("/usr/bin/osascript", ["-e", Self.empty], timeout: 600)
            guard output.status == 0 else { throw Self.error }
        }
    }

    /// Keep the final check immediately adjacent to the Finder command.
    func verifiedEmpty(read: () async throws -> Self, action: () async throws -> Void) async throws -> Self {
        guard !locations.isEmpty, try await read() == self else {
            throw ToolError(tr("Состав Корзины изменился. Проверь список ещё раз.", "Trash changed. Review it again."))
        }
        try Task.checkCancellation()
        try await action()
        return try await read()
    }
}
