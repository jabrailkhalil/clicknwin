import Foundation
import Darwin

struct DiskStamp: Equatable, Sendable {
    let device: dev_t
    let inode: ino_t
    let seconds: Int
    let nanoseconds: Int
    let mode: mode_t
    let flags: UInt32
    let links: nlink_t

    init(_ info: stat) {
        device = info.st_dev
        inode = info.st_ino
        seconds = info.st_mtimespec.tv_sec
        nanoseconds = info.st_mtimespec.tv_nsec
        mode = info.st_mode
        flags = info.st_flags
        links = info.st_nlink
    }

    var modified: Date { Date(timeIntervalSince1970: Double(seconds) + Double(nanoseconds) * 1e-9) }

    static func canonical(_ url: URL) throws -> String {
        guard url.isFileURL, let pointer = realpath(url.path, nil) else {
            throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EINVAL)
        }
        defer { free(pointer) }
        return String(cString: pointer)
    }
}
