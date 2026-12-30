import Foundation

@main
struct ToolTests {
    /// One child exits on TERM, its helper deliberately ignores TERM. The helper
    /// would create a marker after one second if cancellation missed the group.
    static func processFixtures(_ root: URL) async throws {
        let fm = FileManager.default
        let alive = root.appendingPathComponent("started")
        let leaked = root.appendingPathComponent("orphaned")
        let script = """
        (
          trap '' TERM
          printf '%s' "$$" > "$1"
          /bin/sleep 1.3
          printf escaped > "$2"
        ) &
        wait
        """
        let peer = Task { try await MacCommand.run("/bin/sleep", ["1.7"]) }
        let group = Task { try await MacCommand.run("/bin/sh", ["-c", script, "child", alive.path, leaked.path], timeout: 5) }
        let deadline = ContinuousClock.now.advanced(by: .seconds(3))
        var leader: pid_t?
        while leader == nil {
            guard ContinuousClock.now < deadline else { group.cancel(); throw POSIXError(.ETIMEDOUT) }
            try await Task.sleep(for: .milliseconds(10))
            if let value = try? String(contentsOf: alive, encoding: .utf8) { leader = pid_t(value) }
        }
        guard let pid = leader else { throw POSIXError(.ECHILD) }
        precondition(pid > 1 && getpgid(pid) == pid && getsid(pid) == pid && pid != getpgrp())
        group.cancel()
        do { _ = try await group.value; fatalError("Cancellation not reported") } catch is CancellationError {}
        let unaffected = try await peer.value
        precondition(unaffected.status == 0 && !fm.fileExists(atPath: leaked.path))
        print("PASS session isolation, group cancellation with a TERM-resistant helper and unaffected peer")
    }

    static func files(_ root: URL) async throws {
        let fm = FileManager.default
        let url = root.appendingPathComponent("input.txt")
        try Data("review".utf8).write(to: url)
        let selected = try ToolFile(url)
        let plan = try RenameItem.plan([url], find: "input", replace: "result")
        let link = root.appendingPathComponent("linked.txt")
        try fm.createSymbolicLink(at: link, withDestinationURL: url)
        let external = URL(string: "https://example.invalid" + url.path)!
        let nonlocal = URL(string: "file://untrusted.invalid" + url.path)!
        for invalid in [external, nonlocal, link] {
            precondition((try? ToolFile(invalid)) == nil)
            precondition((try? RenameItem.plan([invalid], find: "", replace: "", number: true)) == nil)
        }
        precondition((try? RenameItem.plan([url, url], find: "", replace: "", number: true)) == nil)
        try fm.moveItem(at: url, to: root.appendingPathComponent("old.txt"))
        try Data("review".utf8).write(to: url)
        precondition((try? selected.verify()) == nil && (try? RenameItem.apply(plan)) == nil)
        let owners = FileOwner.parse("p125\0cApp with spaces\0\np614\0cOther\0\n")
        precondition(owners == [FileOwner(pid: 125, command: "App with spaces"), FileOwner(pid: 614, command: "Other")])
        let held = try FileHandle(forReadingFrom: url)
        defer { try? held.close() }
        let active = try await FileOwner.inspect(ToolFile(url))
        precondition(active.contains { $0.pid == getpid() })
        print("PASS stale file rejection, local URLs, symlinks, duplicate inputs and live lsof on fixture")
    }

    static func stagedFile(_ arguments: [String], _ name: String) throws -> URL {
        guard let index = arguments.firstIndex(of: "-P"), arguments.indices.contains(index + 1) else {
            throw POSIXError(.EINVAL)
        }
        let folder = URL(fileURLWithPath: arguments[index + 1], isDirectory: true)
        precondition(folder.lastPathComponent.hasPrefix(".clicknwin-"))
        return folder.appendingPathComponent(name)
    }

    static func downloads(_ root: URL) async throws {
        let fm = FileManager.default
        let single = "https://www.youtube.com/watch?v=Ab1-xyz_234"
        let inputs = [
            single, "  https://youtu.be/Ab1-xyz_234?t=7 ", "https://m.youtube.com/shorts/Ab1-xyz_234/?x=1",
            "https://music.youtube.com/watch?list=abc&v=Ab1-xyz_234", "https://youtube.com/watch?v=Ab1-xyz_234#test"
        ]
        for address in inputs {
            let args = try Conversion.downloadArguments(address, folder: root, audioOnly: false)
            precondition(args.last == single && args.contains("--no-plugin-dirs") && args.contains("--no-playlist"))
            precondition(args.contains("--remux-video") && args.contains("--ignore-config"))
        }
        for address in [
            "https://youtube.com/playlist?list=abc", "https://youtube.com/@channel", "https://youtube.com/",
            "https://youtu.be/Ab1-xyz_234/more", "https://youtube.com/watch?v=short", single + "&v=Ab1-xyz_234",
            "https://youtu.be/Ab1-xyz_2345", "https://youtu.be/abc?list=xyz", "https://youtube.com:8080/watch?v=Ab1-xyz_234",
            "https://youtube.com/watch?v=Ab1-xyz_%2f34", "https://example.invalid/watch?v=Ab1-xyz_234"
        ] {
            precondition((try? Conversion.watchURL(address)) == nil)
        }
        let destination = root.appendingPathComponent("media 50%")
        try fm.createDirectory(at: destination, withIntermediateDirectories: false)
        let prior = destination.appendingPathComponent("File.mp4")
        try Data("prior".utf8).write(to: prior)
        let output = try await Conversion.download(single, folder: destination, audioOnly: false) { args in
            try Data("new".utf8).write(to: stagedFile(args, "File.mp4"))
        }
        let original = try Data(contentsOf: prior)
        let copy = try Data(contentsOf: output)
        precondition(output.lastPathComponent == "File (2).mp4" && original == Data("prior".utf8) && copy == Data("new".utf8))
        for scenario in 0...4 {
            do {
                _ = try await Conversion.download(single, folder: destination, audioOnly: true) { args in
                    precondition(args.contains("--audio-format") && args.contains("mp3"))
                    let url = try stagedFile(args, "test.mp3")
                    switch scenario {
                    case 0: try Data().write(to: url)
                    case 1: try Data(count: 12).write(to: url.appendingPathExtension("part"))
                    case 2:
                        try Data(count: 12).write(to: url)
                        try Data(count: 12).write(to: url.appendingPathExtension("part"))
                    case 3: try FileManager.default.createSymbolicLink(at: url, withDestinationURL: prior)
                    default:
                        try Data(count: 12).write(to: url.appendingPathExtension("part"))
                        throw CancellationError()
                    }
                }
                fatalError("Invalid output accepted")
            } catch is CancellationError { precondition(scenario == 4) }
            catch { precondition(scenario != 4) }
            let remaining = try fm.contentsOfDirectory(atPath: destination.path)
            precondition(Set(remaining) == Set(["File.mp4", "File (2).mp4"]))
        }
        // An unrelated directory taking over the temporary path must survive cleanup.
        let moved = root.appendingPathComponent("moved")
        do {
            _ = try await Conversion.download(single, folder: destination, audioOnly: false) { args in
                let url = try stagedFile(args, "other.mp4")
                let temporary = url.deletingLastPathComponent()
                try FileManager.default.moveItem(at: temporary, to: moved)
                try FileManager.default.createDirectory(at: temporary, withIntermediateDirectories: false)
                try Data("keep".utf8).write(to: url)
            }
            fatalError("Replacement directory accepted")
        } catch let error as POSIXError { precondition(error.code == .ESTALE) }
        let survived = try fm.contentsOfDirectory(at: destination, includingPropertiesForKeys: nil)
        guard let replacement = survived.first(where: { $0.lastPathComponent.hasPrefix(".clicknwin-") }) else {
            throw POSIXError(.ENOENT)
        }
        let preserved = try Data(contentsOf: replacement.appendingPathComponent("other.mp4"))
        precondition(preserved == Data("keep".utf8))
        let audio = root.appendingPathComponent("song.mp3"), movie = root.appendingPathComponent("video.mov")
        for files in [[audio, movie], [movie, audio], [audio]] {
            let formats = Conversion.presets(for: files, image: false)
            precondition(formats.map(\.id) == Conversion.audio.map(\.id))
        }
        print("PASS single-video URLs, mixed media, staged download validation, collision, cancellation and cleanup")
    }

    static func main() async throws {
        let fm = FileManager.default
        let root = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try fm.createDirectory(at: root, withIntermediateDirectories: false)
        defer { try? fm.removeItem(at: root) }
        let items = ["old '1'.txt", "старый old 2.txt"].map { root.appendingPathComponent($0) }
        for item in items { try Data(item.path.utf8).write(to: item) }
        let plan = try RenameItem.plan(items, find: "old", replace: "new")
        precondition(plan.count == 2)
        try RenameItem.apply(plan)
        try RenameItem.apply(plan.map(\.inverse))
        for item in items {
            let actual = try Data(contentsOf: item)
            precondition(actual == Data(item.path.utf8))
        }
        try Data("keep".utf8).write(to: plan[1].target)
        precondition((try? RenameItem.apply(plan)) == nil)
        let keep = try String(contentsOf: plan[1].target, encoding: .utf8)
        precondition(keep == "keep" && items.allSatisfy { fm.fileExists(atPath: $0.path) })
        precondition((try? RenameItem.plan(items, find: "old", replace: "../")) == nil)
        precondition(PlainText.oneLine("  X  X   \r\n \t Y\u{2028} Z ") == "X  X Y Z")
        print("PASS rename, undo, interrupted batch rollback, plain text")

        try await files(root)
        try await downloads(root)
        try await processFixtures(root)
        let result = try await MacCommand.run("/usr/bin/printf", ["%s", "'; echo unsafe"])
        precondition(result.text == "'; echo unsafe")
        let long = try await MacCommand.run("/usr/bin/printf", ["%s", "0123456789"], limit: 3)
        precondition(long.text == "…\n789")
        do {
            _ = try await MacCommand.run("/bin/sleep", ["5"], timeout: 0.1)
            fatalError("timeout not enforced")
        } catch is ToolError {}
        for address in ["file:///etc/hosts", "https://youtube.com.invalid", "https://youtube.com@invalid.com/", "--exec"] {
            precondition((try? Conversion.downloadArguments(address, folder: root, audioOnly: false)) == nil)
        }
        print("PASS literal arguments, output cap, timeout, URL allowlist")
        guard let ffmpeg = MacCommand.locate("ffmpeg") else { print("SKIP FFmpeg not installed"); return }
        let video = root.appendingPathComponent("source.mov")
        _ = try await MacCommand.run(ffmpeg, ["-v","error","-f","lavfi","-i","testsrc2=s=160x120:d=0.25",
                                             "-f","lavfi","-i","sine=duration=0.25","-c:v","mpeg4","-c:a","aac",video.path]).checked()
        let picture = root.appendingPathComponent("source.png")
        _ = try await MacCommand.run(ffmpeg, ["-v","error","-i",video.path,"-frames:v","1",picture.path]).checked()
        var count = 0
        for input in [picture, video] {
            for format in Conversion.presets(for: input, image: input == picture) {
                do {
                    let output = try await format.convert(input, folder: root, image: input == picture)
                    _ = try await MacCommand.run(ffmpeg, ["-v","error","-i",output.path,"-f","null","-"]).checked()
                    count += 1
                } catch { print(format.title, error.localizedDescription); throw error }
            }
        }
        precondition(count == 25)
        print("PASS \(count) media presets, decode and unique output names")
    }
}
