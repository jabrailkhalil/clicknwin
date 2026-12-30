// From Source/macOS:
// mkdir -p dist
// xcrun swiftc -swift-version 6 -O -whole-module-optimization -parse-as-library Core/*.swift \
//   Tests/DiskBenchmark.swift -o dist/DiskBenchmark && dist/DiskBenchmark
import Foundation

@main
struct DiskBenchmark {
    static func main() throws {
        let fm = FileManager.default
        let root = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try fm.createDirectory(at: root, withIntermediateDirectories: false)
        defer { try? fm.removeItem(at: root) }
        for i in 0..<10_000 {
            let name = "Fixture-" + String(i) + (i.isMultiple(of: 100) ? ".txt" : ".bytes")
            try Data(count: i % 7).write(to: root.appendingPathComponent(name))
        }
        let start = DispatchTime.now()
        let disk = try DiskIndex.scan(root)
        let build = DispatchTime.now().uptimeNanoseconds - start.uptimeNanoseconds
        precondition(disk.root.files == 10_000 && disk.skipped == 0)
        print("Index build, 10,000 files · \(Double(build) / 1e6) ms")
        for (term, expected) in [("*.txt", 100), ("ext:txt;png", 100), ("bytes !Fixture-110", 9_890)] {
            var samples: [UInt64] = []
            for _ in 0..<21 {
                let from = DispatchTime.now()
                let result = try disk.matches(DiskQuery(term))
                let elapsed = DispatchTime.now().uptimeNanoseconds - from.uptimeNanoseconds
                precondition(result.total == expected)
                samples.append(elapsed)
            }
            print("\(term) · \(expected) matches · median of 21 queries \(Double(samples.sorted()[10]) / 1e6) ms")
        }
    }
}
