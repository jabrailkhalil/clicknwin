import Foundation

enum MusicSource: String, CaseIterable, Identifiable {
    case local, music, spotify
    var id: String { rawValue }
    var title: String {
        switch self {
        case .local: tr("Файлы", "Files")
        case .music: "Music"
        case .spotify: "Spotify"
        }
    }
    var bundleID: String {
        switch self {
        case .local: ""
        case .music: "com.apple.Music"
        case .spotify: "com.spotify.client"
        }
    }
    enum Control: Sendable {
        case read, previous, toggle, next, shuffle, repeatMode, seek(Double), volume(Double)
    }

    /// The script vocabulary is fixed. Never interpolate titles, file paths or metadata.
    func script(_ control: Control) -> String {
        let action: String
        switch control {
        case .read:
            let duration = self == .spotify ? "(duration of current track) / 1000" : "duration of current track"
            let shuffle = self == .spotify ? "shuffling" : "shuffle enabled"
            let repeating = self == .spotify ? "repeating" : "(song repeat is not off)"
            action = """
            if player state is stopped then return ""
            set trackLength to \(duration)
            return (name of current track as text) & tab & (artist of current track as text) & tab & (player state is playing) & tab & (player position as text) & tab & (trackLength as text) & tab & (sound volume as text) & tab & (\(shuffle) as text) & tab & (\(repeating) as text)
            """
        case .previous: action = "previous track"
        case .toggle: action = "playpause"
        case .next: action = "next track"
        case .volume(let n): action = "set sound volume to \(Int(max(0, min(1,n)) * 100))"
        case .seek(let seconds): action = "set player position to \(Int(max(0, min(86400,seconds))))"
        case .shuffle: action = self == .spotify ? "set shuffling to not shuffling" : "set shuffle enabled to not (shuffle enabled)"
        case .repeatMode:
            action = self == .spotify ? "set repeating to not repeating" : """
            if song repeat is off then
              set song repeat to all
            else
              set song repeat to off
            end if
            """
        }
        let name = self == .spotify ? "Spotify" : "Music"
        return """
        if application "\(name)" is not running then return ""
        tell application "\(name)"
        \(action)
        end tell
        """
    }
}

struct NowPlaying: Sendable {
    let title: String
    let artist: String
    let playing: Bool
    let position: Double
    let duration: Double
    let volume: Double
    let shuffle: Bool
    let repeating: Bool
    init?(_ line: String) {
        let fields = line.components(separatedBy: "\t")
        func number(_ s: String) -> Double {
            let value = Double(s.replacingOccurrences(of: ",", with: ".")) ?? 0
            return value.isFinite ? max(0, value) : 0
        }
        guard fields.count == 8 else { return nil }
        title = fields[0]; artist = fields[1]; playing = fields[2] == "true"
        position = number(fields[3]); duration = number(fields[4])
        volume = min(1, number(fields[5]) / 100)
        shuffle = fields[6] == "true"; repeating = fields[7] == "true"
    }
}
