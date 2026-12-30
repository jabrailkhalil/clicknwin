import Foundation
import Darwin

/// A cancelled scan stays scoped to its folder. Only an explicit change can broaden
/// the search to other volumes. During the scan, Spotlight can offer early matches.
enum DiskSearchScope: Equatable, Sendable {
    case all, indexing(URL), indexed(URL), stopped(URL)

    init(all: Bool, folder: URL?, scanning: Bool, indexed: Bool) {
        guard !all, let folder else { self = .all; return }
        if scanning { self = .indexing(folder) }
        else if indexed { self = .indexed(folder) }
        else { self = .stopped(folder) }
    }

    var usesSpotlight: Bool {
        switch self {
        case .all, .indexing: true
        case .indexed, .stopped: false
        }
    }

    var previewFolder: URL? {
        if case .indexing(let folder) = self { return folder }
        return nil
    }
}

/// Mirrors FindIndex's space-separated terms, quotes, !negation, ext:lists and component masks.
struct DiskQuery: Sendable {
    enum Kind: Sendable, CaseIterable { case all, files, folders, apps }
    struct Term: Sendable {
        let excluded: Bool
        let text: String
        let extensions: [String]
        let folder: [String]
        let absolute: Bool
        let wildcard: Bool
        let suffix: String?
        let required: UInt64

        init(_ value: String, _ excluded: Bool) {
            self.excluded = excluded
            let raw = DiskQuery.fold(value)
            if raw.hasPrefix("ext:") {
                extensions = raw.dropFirst(4).split(separator: ";").map { "." + $0.drop(while: { $0 == "." }) }
            } else { extensions = [] }
            absolute = raw.hasPrefix("/")
            let path = raw.split(separator: "/", omittingEmptySubsequences: false)
            folder = path.dropLast().filter { !$0.isEmpty }.map(String.init)
            let leaf = path.last.map(String.init) ?? ""
            text = leaf
            wildcard = leaf.contains("*") || leaf.contains("?")
            suffix = leaf.hasPrefix("*.") && !leaf.dropFirst().contains("*") && !leaf.contains("?")
                ? String(leaf.dropFirst()) : nil
            if !extensions.isEmpty {
                required = extensions.count == 1 ? DiskQuery.signature(extensions[0]) : 0
            } else if wildcard {
                required = leaf.split(whereSeparator: { $0 == "*" || $0 == "?" }).reduce(UInt64(0)) {
                    $0 | DiskQuery.signature(String($1))
                }
            } else { required = DiskQuery.signature(leaf) }
        }

        func accepts(name: String, directory: Bool, parent: String) -> Bool {
            // An application bundle is a directory to fts and Spotlight, but a
            // user can look up its extension like any other Finder item.
            if !extensions.isEmpty {
                return (!directory || name.hasSuffix(".app")) && extensions.contains(where: name.hasSuffix)
            }
            if let suffix {
                guard !directory || name.hasSuffix(".app"), name.hasSuffix(suffix) else { return false }
            } else if wildcard {
                guard DiskQuery.glob(text, name) else { return false }
            } else if absolute || !folder.isEmpty {
                guard name.hasPrefix(text) else { return false }
            } else { return DiskQuery.contains(name, text) }

            if folder.isEmpty { return true }
            let parts = DiskQuery.fold(parent).split(separator: "/")
            guard parts.count >= folder.count else { return false }
            for start in 0...(absolute ? 0 : parts.count - folder.count) {
                if folder.indices.allSatisfy({ DiskQuery.glob(folder[$0], String(parts[start + $0])) }) {
                    return true
                }
            }
            return false
        }
    }

    let terms: [Term]
    let kind: Kind
    let mask: UInt64
    private let alternatives: [UInt64]
    let first: String

    init(_ raw: String, kind: Kind = .all) {
        self.kind = kind
        let source = raw.trimmingCharacters(in: .whitespacesAndNewlines)
            .replacingOccurrences(of: "\\", with: "/")
        var parsed: [Term] = []
        var quoted = false, negative = false
        var token = ""
        func finish() {
            if !token.isEmpty {
                let excluded = negative && token.count > 1
                parsed.append(Term(excluded ? String(token.dropFirst()) : token, excluded))
            }
            token = ""
            negative = false
        }
        // Finder copies an unquoted absolute path, possibly with spaces.
        var absolute = source.hasPrefix("/")
        for i in source.indices {
            let c = source[i]
            if c == "\"" { quoted.toggle(); continue }
            if !quoted && c.isWhitespace {
                if absolute {
                    let remainder = source[source.index(after: i)...]
                    if !remainder.hasPrefix("!") && !remainder.hasPrefix("\"") &&
                        !remainder.hasPrefix("ext:") && !remainder.hasPrefix("*.") {
                        token.append(c)
                        continue
                    }
                    absolute = false
                }
                finish()
            } else {
                if token.isEmpty { negative = !quoted && c == "!" }
                token.append(c)
            }
        }
        finish()
        terms = parsed
        mask = parsed.filter { !$0.excluded }.reduce(0) { $0 | $1.required }
        // A list of extensions is a union. Only use a positive term as
        // a prefilter, then evaluate the full query on surviving entries.
        let list = parsed.first { !$0.excluded && (2...16).contains($0.extensions.count) }
        alternatives = list?.extensions.map(Self.signature) ?? []
        first = parsed.first(where: { !$0.excluded })?.text ?? ""
    }

    static func fold(_ text: String) -> String {
        let lowered = text.lowercased()
        return lowered.utf8.allSatisfy { $0 < 128 } ? lowered : lowered.precomposedStringWithCanonicalMapping
    }

    static func signature(_ name: String) -> UInt64 {
        // Mandatory byte pairs let a query reject most entries before inspecting the path.
        var last: UInt64?, result: UInt64 = 0
        for byte in name.utf8 {
            if let last { result |= 1 &<< ((last &* 131) ^ UInt64(byte)) }
            last = UInt64(byte)
        }
        return result
    }

    func mayMatch(_ candidate: UInt64) -> Bool {
        (candidate & mask) == mask &&
            (alternatives.isEmpty || alternatives.contains { (candidate & $0) == $0 })
    }

    func matches(_ item: DiskIndex.Entry, mask candidate: UInt64) -> Bool {
        guard kind != .apps else { return false }
        if kind == .files && item.directory || kind == .folders && !item.directory { return false }
        for term in terms {
            if term.excluded && (candidate & term.required) != term.required { continue }
            if term.accepts(name: item.folded, directory: item.directory, parent: item.parentPath) == term.excluded {
                return false
            }
        }
        return true
    }

    func matches(name: String, directory: Bool, parent: String) -> Bool {
        for term in terms {
            if term.accepts(name: name, directory: directory, parent: parent) == term.excluded { return false }
        }
        return true
    }

    func includesApplications(in scope: DiskSearchScope) -> Bool {
        if kind == .apps { return true }
        return kind == .all && scope == .all && !terms.isEmpty && terms.allSatisfy { term in
            guard term.folder.isEmpty, !term.absolute else { return false }
            if !term.extensions.isEmpty { return term.extensions.contains(".app") }
            return !term.text.contains(":") && (!term.wildcard || term.text.hasSuffix(".app"))
        }
    }

    func matchesApplication(_ url: URL) -> Bool {
        if terms.isEmpty { return kind == .apps }
        let display = Self.fold(url.deletingPathExtension().lastPathComponent)
        let filename = Self.fold(url.lastPathComponent)
        let folder = url.deletingLastPathComponent().path
        for term in terms {
            let accepted = term.accepts(name: display, directory: false, parent: folder)
                || term.accepts(name: filename, directory: false, parent: folder)
            if accepted == term.excluded { return false }
        }
        return true
    }

    func rank(_ foldedName: String) -> Int {
        foldedName == first ? 0 : foldedName.hasPrefix(first) ? 1 : 2
    }

    // Both strings have been NFC-normalized and folded at index/query construction.
    // Avoid allocating an NSString for each literal substring test.
    static func contains(_ value: String, _ token: String) -> Bool {
        guard !token.isEmpty, !value.isEmpty else { return token.isEmpty }
        let found = value.utf8.withContiguousStorageIfAvailable { data in
            token.utf8.withContiguousStorageIfAvailable { needle in
                memmem(data.baseAddress, data.count, needle.baseAddress, needle.count) != nil
            } ?? value.contains(token)
        }
        return found ?? value.contains(token)
    }

    static func glob(_ pattern: String, _ value: String) -> Bool {
        if pattern == "*" { return true }
        let tokens = Array(pattern), name = Array(value)
        var i = 0, j = 0, star: Int?, retry = 0
        while j < name.count {
            if i < tokens.count && tokens[i] == "*" {
                star = i
                retry = j
                i += 1
            } else if i < tokens.count && (tokens[i] == "?" || tokens[i] == name[j]) {
                i += 1
                j += 1
            } else if let star {
                retry += 1
                j = retry
                i = star + 1
            } else { return false }
        }
        return tokens.dropFirst(i).allSatisfy { $0 == "*" }
    }
}

extension DiskQuery {
    /// NSMetadataQuery raises NSInvalidArgumentException for AND/OR with fewer than two
    /// operands. Always emit a direct comparison for a single operand. Paths and complex
    /// masks are rechecked with the same matcher used by the in-memory file index.
    var spotlightPredicate: NSPredicate {
        var predicates: [NSPredicate] = []
        for term in terms {
            if term.excluded && (!term.folder.isEmpty || term.absolute) { continue }
            let condition: NSPredicate
            if !term.extensions.isEmpty {
                let extensions = term.extensions.map { NSPredicate(format: "%K ENDSWITH[c] %@", NSMetadataItemFSNameKey, $0) }
                condition = extensions.count == 1 ? extensions[0] : NSCompoundPredicate(orPredicateWithSubpredicates: extensions)
            } else if let suffix = term.suffix {
                condition = NSPredicate(format: "%K ENDSWITH[c] %@", NSMetadataItemFSNameKey, suffix)
            } else if term.wildcard {
                // Spotlight wildcard semantics can differ for question marks and repeated
                // stars. Narrow with a mandatory literal, then test the full pattern locally.
                guard !term.excluded, let literal = term.text.split(whereSeparator: { $0 == "*" || $0 == "?" })
                    .max(by: { $0.count < $1.count }) else { continue }
                condition = NSPredicate(format: "%K CONTAINS[c] %@", NSMetadataItemFSNameKey, String(literal))
            } else {
                if term.text.isEmpty { continue }
                condition = NSPredicate(format: "%K CONTAINS[c] %@", NSMetadataItemFSNameKey, term.text)
            }
            predicates.append(term.excluded ? NSCompoundPredicate(notPredicateWithSubpredicate: condition) : condition)
        }
        if kind == .folders || kind == .files {
            let folders = NSPredicate(format: "kMDItemContentTypeTree == 'public.folder'")
            predicates.append(kind == .folders ? folders : NSCompoundPredicate(notPredicateWithSubpredicate: folders))
        }
        switch predicates.count {
        case 0: return NSPredicate(format: "%K LIKE %@", NSMetadataItemFSNameKey, "*")
        case 1: return predicates[0]
        default: return NSCompoundPredicate(andPredicateWithSubpredicates: predicates)
        }
    }
}
