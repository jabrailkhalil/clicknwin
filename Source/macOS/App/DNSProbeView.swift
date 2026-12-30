import SwiftUI

struct DNSProbeView: View {
    let model: Workspace
    @ViewState private var job: Task<Void, Never>?
    @ViewState private var rows: [DNSProbe] = []

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Button(tr("Сравнить время ответа DNS…", "Compare DNS response times…")) { measure() }
                    .disabled(job != nil)
                if job != nil {
                    ProgressView().controlSize(.small)
                    Button(tr("Остановить", "Stop")) { job?.cancel() }
                }
            }
            if !rows.isEmpty {
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 135))], alignment: .leading) {
                    ForEach(rows) { row in
                        VStack(alignment: .leading, spacing: 4) {
                            Text(row.name).bold()
                            Text(row.address).font(.caption).foregroundStyle(.secondary)
                            Text(row.latency.map { "\($0) ms" } ?? tr("Нет ответа", "No response"))
                        }
                    }
                }
            }
        }.panel().onDisappear { job?.cancel() }
    }

    private func measure() {
        let detail = tr("Один запрос example.com к каждому из четырёх публичных DNS через текущий маршрут Mac. Сетевые настройки останутся прежними.",
                        "Send one example.com query to each of four public DNS servers over the current Mac route. Network settings stay unchanged.")
        guard job == nil, model.confirm("DNS", detail, tr("Проверить", "Check")) else { return }
        rows = []
        job = Task {
            defer { job = nil }
            do { rows = try await DNSProbe.measure() }
            catch is CancellationError {} catch { model.report(error.localizedDescription) }
        }
    }
}
