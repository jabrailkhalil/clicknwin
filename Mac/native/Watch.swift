import CoreServices
import Darwin
import Foundation

// Each search window owns a bounded queue. Event delivery and WebKit messages
// both run on the main queue. A hidden panel preserves notifications for reuse.
final class FileWatch {
    private var stream: FSEventStreamRef?
    private var root = ""
    private var pending = Set<String>()
    private var rescan = false

    func stop() {
        if let source = stream {
            stream = nil
            FSEventStreamStop(source)
            FSEventStreamInvalidate(source)
            FSEventStreamRelease(source)
        }
        pending.removeAll()
        root = ""
        rescan = false
    }

    func start(_ path: String) -> Bool {
        if stream != nil && path == root { return true }
        stop()
        var isDirectory: ObjCBool = false
        guard path.hasPrefix("/"), !path.hasPrefix("//"),
              FileManager.default.fileExists(atPath: path, isDirectory: &isDirectory),
              isDirectory.boolValue, let resolved = realpath(path, nil)
        else { return false }
        defer { free(resolved) }
        // Foundation can shorten /private/var to /var. Match Python's
        // Path.resolve and the path returned by FSEvents byte for byte.
        guard String(cString: resolved) == path else { return false }
        var context = FSEventStreamContext(version: 0,
                                          info: Unmanaged.passUnretained(self).toOpaque(),
                                          retain: nil, release: nil, copyDescription: nil)
        let receive: FSEventStreamCallback = { source, info, count, raw, flags, _ in
            guard let info = info else { return }
            let watcher = Unmanaged<FileWatch>.fromOpaque(info).takeUnretainedValue()
            guard watcher.stream == source else { return }
            // Without UseCFTypes the event paths are a C array of UTF-8 strings.
            let names = raw.assumingMemoryBound(to: UnsafePointer<CChar>.self)
            for i in 0..<count {
                watcher.record(String(cString: names[i]), flags[i])
                if watcher.rescan { break }
            }
        }
        let flags = FSEventStreamCreateFlags(kFSEventStreamCreateFlagWatchRoot |
                                              kFSEventStreamCreateFlagNoDefer)
        guard let source = FSEventStreamCreate(kCFAllocatorDefault, receive, &context,
                [path] as CFArray, FSEventStreamEventId(kFSEventStreamEventIdSinceNow),
                0.45, flags) else { return false }
        FSEventStreamSetDispatchQueue(source, DispatchQueue.main)
        guard FSEventStreamStart(source) else {
            FSEventStreamInvalidate(source)
            FSEventStreamRelease(source)
            return false
        }
        stream = source
        root = path
        return true
    }

    func record(_ event: String, _ flags: FSEventStreamEventFlags) {
        if rescan { return }
        let dropped = FSEventStreamEventFlags(kFSEventStreamEventFlagMustScanSubDirs |
                      kFSEventStreamEventFlagUserDropped | kFSEventStreamEventFlagKernelDropped |
                      kFSEventStreamEventFlagRootChanged | kFSEventStreamEventFlagEventIdsWrapped)
        if flags & dropped == 0 {
            let path = event.count > 1 && event.hasSuffix("/") ? String(event.dropLast()) : event
            if path == root || path.hasPrefix(root == "/" ? "/" : root + "/") {
                pending.insert(path)
                if pending.count <= 500 { return }
            }
        }
        pending.removeAll()
        rescan = true
    }

    func take(_ path: String) -> [String: Any] {
        guard path == root, stream != nil else { return ["rescan": true, "paths": [String]()] }
        defer { pending.removeAll(keepingCapacity: true); rescan = false }
        return ["rescan": rescan, "paths": Array(pending)]
    }

    deinit { stop() }
}
