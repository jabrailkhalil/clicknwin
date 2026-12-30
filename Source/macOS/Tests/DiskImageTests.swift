import Foundation
import Darwin

@main
struct DiskImageTests {
    static func main() async {
        do { try await run() }
        catch {
            FileHandle.standardError.write(Data("FAIL DiskImageTests: \(error.localizedDescription)\n".utf8))
            exit(1)
        }
    }

    private static func run() async throws {
        let fm = FileManager.default
        let box = URL(fileURLWithPath: fm.currentDirectoryPath, isDirectory: true)
            .appendingPathComponent("dist/DiskImageTests-" + UUID().uuidString, isDirectory: true)
        let app = box.appendingPathComponent("Проба 'DMG'.app", isDirectory: true)
        let versions = app.appendingPathComponent("Contents/Versions", isDirectory: true)
        let nested = versions.appendingPathComponent("A", isDirectory: true)
        try fm.createDirectory(at: nested, withIntermediateDirectories: true)
        defer { try? fm.removeItem(at: box) }
        let source = nested.appendingPathComponent("example")
        let bytes = Data("fixture".utf8)
        try bytes.write(to: source)
        try fm.createSymbolicLink(atPath: versions.appendingPathComponent("Current").path, withDestinationPath: "A")
        let output = box.appendingPathComponent(DiskImagePlan.suggestedName(for: app), isDirectory: false)
        let alias = box.appendingPathComponent("alias", isDirectory: true)
        try fm.createSymbolicLink(at: alias, withDestinationURL: nested)
        let occupied = box.appendingPathComponent("existing.dmg")
        try bytes.write(to: occupied)
        let dangling = box.appendingPathComponent("dangling.dmg")
        try fm.createSymbolicLink(at: dangling, withDestinationURL: box.appendingPathComponent("missing"))
        for invalid in [app.appendingPathComponent("inside.dmg"), nested.appendingPathComponent("nested.dmg"),
                        alias.appendingPathComponent("recursive.dmg"), occupied, dangling,
                        box.appendingPathComponent("bad:name.dmg"), box.appendingPathComponent("file.iso"),
                        URL(string: "https://example.invalid/file.dmg")!] {
            precondition((try? DiskImagePlan(source: app, destination: invalid)) == nil)
        }
        precondition((try? DiskImagePlan(source: alias, destination: output)) == nil)
        precondition((try? DiskImagePlan(source: source, destination: output)) == nil)
        try fm.setAttributes([.posixPermissions: 0o555], ofItemAtPath: nested.path)
        defer { try? fm.setAttributes([.posixPermissions: 0o755], ofItemAtPath: nested.path) }
        let plan = try DiskImagePlan(source: app, destination: output)
        precondition(plan.destination.lastPathComponent == "Проба 'DMG'.dmg")
        precondition(plan.count == 5 && plan.bytes == bytes.count && plan.links == 1)
        print("PASS image plan, local source, symlinks, no recursion through aliases, no replacement")

        let task = Task {
            try await plan.create { step in
                if step == .creating {
                    let staging = try? FileManager.default.contentsOfDirectory(at: box, includingPropertiesForKeys: nil)
                        .first { $0.lastPathComponent.hasPrefix(".clicknwin-image-") }
                    let file = staging?.appendingPathComponent("Contents/Проба 'DMG'.app/Contents/Versions/Current/example")
                    precondition(file.flatMap { try? Data(contentsOf: $0) } == bytes)
                    withUnsafeCurrentTask { $0?.cancel() }
                }
            }
        }
        do { _ = try await task.value; fatalError("Cancelled image published") } catch is CancellationError {}
        try checkClean(box, output: output)
        let mode = try fm.attributesOfItem(atPath: nested.path)[.posixPermissions] as? Int
        precondition(mode == 0o555)
        try fm.setAttributes([.posixPermissions: 0o755], ofItemAtPath: nested.path)
        let fresh = try DiskImagePlan(source: app, destination: output)
        let date = try fm.attributesOfItem(atPath: source.path)[.modificationDate] as! Date
        try Data("changed".utf8).write(to: source)
        try fm.setAttributes([.modificationDate: date], ofItemAtPath: source.path)
        do { _ = try await fresh.create(); fatalError("Accepted modified source") } catch is ToolError {}
        try bytes.write(to: source)
        let collision = try DiskImagePlan(source: app, destination: output)
        try bytes.write(to: output)
        do { _ = try await collision.create(); fatalError("Replaced destination") } catch is CocoaError {}
        let kept = try Data(contentsOf: output)
        precondition(kept == bytes)
        try fm.removeItem(at: output)
        try checkClean(box, output: output)
        print("PASS bundle wrapper, nested change, occupied destination, cancellation and staging cleanup")

        try await folderCopies(in: box, native: CommandLine.arguments.contains("--create"))
        // Optional because hdiutil needs the macOS disk image service. Never attach the result.
        if CommandLine.arguments.contains("--create") {
            let original = try DiskImagePlan(source: app, destination: output)
            var rejected = false
            do {
                _ = try await original.create { stage in
                    if stage == .checking { try? Data("changed".utf8).write(to: source) }
                }
            } catch is ToolError { rejected = true }
            let changed = try Data(contentsOf: source)
            precondition(rejected && changed == Data("changed".utf8))
            try checkClean(box, output: output)
            try bytes.write(to: source)
            let current = try DiskImagePlan(source: app, destination: output)
            let image = try await current.create()
            let file = try ToolFile(image)
            let read = try Data(contentsOf: source)
            precondition(file.size > 0 && read == bytes)
            _ = try await MacCommand.run("/usr/bin/hdiutil", ["verify", "-nocache", image.path]).checked()
            let format = try await MacCommand.run("/usr/bin/hdiutil", ["imageinfo", "-format", image.path]).checked()
            precondition(format.contains("UDZO"))
            print("PASS live UDZO create, independent verification, source change before publication and intact source")
        }
    }

    private static func checkClean(_ box: URL, output: URL) throws {
        let children = try FileManager.default.contentsOfDirectory(atPath: box.path)
        precondition(!children.contains { $0.hasPrefix(".clicknwin-image-") })
        precondition(!FileManager.default.fileExists(atPath: output.path))
    }
}

private extension DiskImageTests {
    static func stagedCopy(in box: URL, name: String) throws -> URL {
        let entries = try FileManager.default.contentsOfDirectory(at: box, includingPropertiesForKeys: nil)
        let staging = entries.filter { $0.lastPathComponent.hasPrefix(".clicknwin-image-") }
        guard staging.count == 1, let first = staging.first else { throw POSIXError(.ENOENT) }
        return first.appendingPathComponent(name, isDirectory: true)
    }

    static func contents(_ url: URL, equal expected: Data) throws {
        let actual = try Data(contentsOf: url)
        precondition(actual == expected)
    }

    static func folderCopies(in box: URL, native: Bool) async throws {
        let fm = FileManager.default
        let input = box.appendingPathComponent("Папка APFS 'тест'", isDirectory: true)
        let nested = input.appendingPathComponent("е́", isDirectory: true)
        try fm.createDirectory(at: nested, withIntermediateDirectories: true)
        let payload = input.appendingPathComponent("payload.txt")
        let bytes = Data(repeating: 65, count: 1_048_713)
        try bytes.write(to: payload)
        try Data().write(to: nested.appendingPathComponent("empty"))
        let hard = nested.appendingPathComponent("binary")
        try Data("fixture".utf8).write(to: hard)
        try fm.setAttributes([.posixPermissions: 0o755], ofItemAtPath: hard.path)
        try fm.linkItem(at: hard, to: nested.appendingPathComponent("hardlink"))
        try fm.createSymbolicLink(atPath: input.appendingPathComponent("dangling").path, withDestinationPath: "missing")
        try fm.createSymbolicLink(atPath: input.appendingPathComponent("recursive").path, withDestinationPath: ".")
        let external = box.appendingPathComponent("external")
        try bytes.write(to: external)
        try fm.createSymbolicLink(at: input.appendingPathComponent("external"), withDestinationURL: external)
        var marker: UInt8 = 47
        precondition(setxattr(payload.path, "dev.clicknwin.fixture", &marker, 1, 0, 0) == 0)
        let fork = Data(repeating: 82, count: 600_000)
        try fork.withUnsafeBytes { bytes in
            guard setxattr(payload.path, "com.apple.ResourceFork", bytes.baseAddress, bytes.count, 0, 0) == 0 else {
                throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO)
            }
        }
        let original = try ToolFile(payload)
        let destination = box.appendingPathComponent("Копия", isDirectory: true)
        let alias = box.appendingPathComponent("inside-link", isDirectory: true)
        try fm.createSymbolicLink(at: alias, withDestinationURL: nested)
        for mode in [DiskImagePlan.Mode.compress, .expand] {
            for invalid in [input, nested.appendingPathComponent("inside"), alias.appendingPathComponent("inside"),
                            external, box.appendingPathComponent("dangling.dmg"), box.appendingPathComponent("bad:name"),
                            box.appendingPathComponent("new.app"), URL(string: "https://example.invalid/copy")!] {
                precondition((try? DiskImagePlan(source: input, destination: invalid, mode: mode)) == nil)
            }
            precondition((try? DiskImagePlan(source: alias, destination: destination, mode: mode)) == nil)
            precondition((try? DiskImagePlan(source: payload, destination: destination, mode: mode)) == nil)
            precondition(mode.dittoOptions.contains("--noclone") && mode.dittoOptions.contains("--qtn"))
        }
        let plan = try DiskImagePlan(source: input, destination: destination, mode: .expand)
        precondition(plan.stats.files == 3 && plan.links == 3 && plan.apps == 0)
        let result = try await plan.execute()
        precondition(result.mode == .expand && result.url == destination && result.after?.compressed == 0)
        precondition(result.after?.files == 3 && result.before.allocated > 0)
        let copied = destination.appendingPathComponent("payload.txt")
        try contents(copied, equal: bytes)
        var forkCopy = Data(repeating: 0, count: fork.count)
        let received = forkCopy.withUnsafeMutableBytes { raw in
            getxattr(copied.path, "com.apple.ResourceFork", raw.baseAddress, raw.count, 0, 0)
        }
        precondition(received == fork.count && forkCopy == fork)
        marker = 0
        precondition(getxattr(copied.path, "dev.clicknwin.fixture", &marker, 1, 0, 0) == 1 && marker == 47)
        for name in ["dangling", "recursive", "external"] {
            let from = try fm.destinationOfSymbolicLink(atPath: input.appendingPathComponent(name).path)
            let to = try fm.destinationOfSymbolicLink(atPath: destination.appendingPathComponent(name).path)
            precondition(from == to)
        }
        let executable = try ToolFile(destination.appendingPathComponent("е́/binary"))
        let link = try ToolFile(destination.appendingPathComponent("е́/hardlink"))
        precondition(executable.stamp.inode == link.stamp.inode && executable.stamp.mode & 0o111 != 0)
        precondition((try? DiskImagePlan(source: input, destination: destination, mode: .expand)) == nil)
        try original.verify()
        try contents(external, equal: bytes)
        print("PASS independent folder copy, metadata, hard links, executable bit, broken, external and recursive symlinks")

        let rejected = box.appendingPathComponent("Rejected", isDirectory: true)
        let attempt = try DiskImagePlan(source: input, destination: rejected, mode: .expand)
        for when in [DiskImagePlan.Step.staging, .comparing, .checking] {
            let cancel = Task {
                try await attempt.execute { step in
                    if step == when { withUnsafeCurrentTask { $0?.cancel() } }
                }
            }
            do { _ = try await cancel.value; fatalError("Published cancelled copy") } catch is CancellationError {}
            try checkClean(box, output: rejected)
        }
        do {
            _ = try await attempt.execute { step in
                guard step == .staging else { return }
                let stage = try stagedCopy(in: box, name: rejected.lastPathComponent)
                try FileManager.default.createSymbolicLink(at: stage, withDestinationURL: external)
            }
            fatalError("Followed a staging substitution")
        } catch is CocoaError {}
        try checkClean(box, output: rejected)
        try contents(external, equal: bytes)
        for scenario in 0...4 {
            do {
                _ = try await attempt.execute { step in
                    guard step == (scenario == 3 ? .checking : .comparing) else { return }
                    let stage = try stagedCopy(in: box, name: rejected.lastPathComponent)
                    let item = stage.appendingPathComponent("payload.txt")
                    if scenario == 0 {
                        try Data().write(to: item) // observed ditto failure with a successful exit
                    } else if scenario == 4 {
                        var different = UInt8(90)
                        guard setxattr(item.path, "com.apple.ResourceFork", &different, 1, 599_999, 0) == 0 else {
                            throw POSIXError(.EIO)
                        }
                    } else if scenario == 2 {
                        let symlink = stage.appendingPathComponent("dangling")
                        try FileManager.default.removeItem(at: symlink)
                        try FileManager.default.createSymbolicLink(atPath: symlink.path, withDestinationPath: "other")
                    } else {
                        let fd = try FileHandle(forWritingTo: item)
                        try fd.seek(toOffset: UInt64(bytes.count - 1))
                        try fd.write(contentsOf: [UInt8(66)]) // same length, last short chunk
                        try fd.close()
                    }
                }
                fatalError("Published mismatched data")
            } catch let error as ToolError {
                if scenario == 1 || scenario == 4 { precondition(error.detail == FolderCopyVerifier.mismatch(payload.path).detail) }
            }
            try checkClean(box, output: rejected)
            try original.verify()
        }
        do {
            _ = try await attempt.execute { stage in
                if stage == .checking { try bytes.write(to: rejected, options: .withoutOverwriting) }
            }
            fatalError("Replaced a destination created during verification")
        } catch is CocoaError {}
        try contents(rejected, equal: bytes)
        try fm.removeItem(at: rejected)
        try checkClean(box, output: rejected)
        do {
            _ = try await attempt.execute { stage in
                if stage == .checking {
                    try Data(repeating: 66, count: bytes.count).write(to: payload)
                    try FileManager.default.setAttributes([.modificationDate: original.stamp.modified], ofItemAtPath: payload.path)
                }
            }
            fatalError("Published after source mutation")
        } catch is ToolError {}
        try checkClean(box, output: rejected)
        try bytes.write(to: payload)
        print("PASS cancellation, late conflict, zero-byte copy, equal-length corruption, changed link, final source and copy stamps")

        if native {
            try fork.withUnsafeBytes { bytes in
                guard setxattr(payload.path, "com.apple.ResourceFork", bytes.baseAddress, bytes.count, 0, 0) == 0 else {
                    throw POSIXError(.EIO)
                }
            }
            let folder = box.appendingPathComponent("Packed", isDirectory: true)
            let packed = try await DiskImagePlan(source: input, destination: folder, mode: .compress).execute()
            precondition(packed.after?.files == 3 && packed.signedApps == 0)
            try contents(folder.appendingPathComponent("payload.txt"), equal: bytes)
            print("PASS native compressed folder, verified contents, resource fork and links")
            try await signedRoundTrip(in: box, bytes: bytes)
        }
    }

    static func signedRoundTrip(in box: URL, bytes: Data) async throws {
        let fm = FileManager.default
        let app = box.appendingPathComponent("Проба 'APFS'.app", isDirectory: true)
        let contentsDir = app.appendingPathComponent("Contents", isDirectory: true)
        let executable = contentsDir.appendingPathComponent("MacOS/Probe")
        let resource = contentsDir.appendingPathComponent("Resources/payload.txt")
        for file in [executable, resource] {
            try fm.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        }
        try bytes.write(to: resource)
        let fields = ["CFBundleIdentifier": "dev.clicknwin.fixture", "CFBundlePackageType": "APPL",
                      "CFBundleName": "Probe", "CFBundleExecutable": "Probe", "CFBundleVersion": "1"]
        let plist = try PropertyListSerialization.data(fromPropertyList: fields, format: .xml, options: 0)
        try plist.write(to: contentsDir.appendingPathComponent("Info.plist"))
        // A valid unsigned fixture remains unsigned. Neither fixture is launched.
        try Data("#!/bin/sh\nexit 0\n".utf8).write(to: executable)
        try fm.setAttributes([.posixPermissions: 0o755], ofItemAtPath: executable.path)
        let plain = box.appendingPathComponent("Unsigned.app", isDirectory: true)
        let unsigned = try await DiskImagePlan(source: app, destination: plain, mode: .expand).execute()
        precondition(unsigned.signedApps == 0)
        print("PASS unsigned app copied without adding a signature")
        // Sign a fresh copy of the test binary in the disposable bundle, never the running test itself.
        try Data(contentsOf: URL(fileURLWithPath: CommandLine.arguments[0])).write(to: executable, options: .atomic)
        try fm.setAttributes([.posixPermissions: 0o755], ofItemAtPath: executable.path)
        _ = try await MacCommand.run("/usr/bin/codesign", ["--force", "--sign", "-", "--timestamp=none", app.path]).checked()
        let input = try ToolFile(resource)
        let original = try FolderCopyVerifier.signatures([""], in: app)
        precondition(original.count == 1)
        let compressed = box.appendingPathComponent(DiskImagePlan.suggestedName(for: app, mode: .compress), isDirectory: true)
        let restored = box.appendingPathComponent(DiskImagePlan.suggestedName(for: app, mode: .expand), isDirectory: true)
        precondition((try? DiskImagePlan(source: app, destination: box.appendingPathComponent("Wrong"), mode: .compress)) == nil)
        let plan = try DiskImagePlan(source: app, destination: compressed, mode: .compress)
        let first = try await plan.execute()
        guard let packed = first.after, packed.compressed > 0, first.signedApps == 1 else {
            throw ToolError("Expected APFS compression on a signed app fixture")
        }
        let second = try await DiskImagePlan(source: compressed, destination: restored, mode: .expand).execute()
        precondition(second.before == packed && second.after?.compressed == 0 && second.signedApps == 1)
        for appURL in [app, compressed, restored] {
            let verified = try FolderCopyVerifier.signatures([""], in: appURL)
            precondition(verified == original)
            _ = try await MacCommand.run("/usr/bin/codesign", ["--verify", "--strict", "--deep", "--all-architectures", appURL.path]).checked()
            let file = appURL.appendingPathComponent("Contents/Resources/payload.txt")
            try contents(file, equal: bytes)
            let info = try ToolFile(file)
            precondition((info.stamp.flags & UInt32(UF_COMPRESSED) != 0) == (appURL == compressed))
        }
        try input.verify()
        print("PASS signed APFS app, compressed files \(packed.compressed)/\(packed.files), allocated bytes \(first.before.allocated) → \(packed.allocated) → \(second.after!.allocated)")
        try Data("bad".utf8).write(to: resource)
        let invalid = box.appendingPathComponent("Rejected.app", isDirectory: true)
        let damaged = try DiskImagePlan(source: app, destination: invalid, mode: .expand)
        do { _ = try await damaged.execute(); fatalError("Accepted an invalid signature") } catch is ToolError {}
        try checkClean(box, output: invalid)
        print("PASS rejected an invalid application signature without publication")
    }
}
