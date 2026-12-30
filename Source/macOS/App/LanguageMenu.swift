import SwiftUI

struct LanguageMenu: View {
    @AppOption("language") private var language = "system"
    var body: some View {
        Menu {
            Picker(tr("Язык", "Language"), selection: $language) {
                ForEach(MacLanguage.modes, id: \.self) { mode in
                    Text(MacLanguage.names[mode] ?? tr("Как в системе", "Use system language")).tag(mode)
                }
            }.pickerStyle(.inline)
        } label: { Image(systemName: "globe") }
            .help(tr("Язык", "Language"))
    }
}
