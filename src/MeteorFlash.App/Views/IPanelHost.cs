using MeteorFlash.Core;
using MeteorFlash.Core.Translation;

namespace MeteorFlash.App.Views;

public interface IPanelHost
{
    SettingsStore Store { get; }
    AppSettings Settings { get; }
    TranslationCoordinator Coordinator { get; }
    void SaveSettings();
    void ApplySettingsChanges();
    void OpenConfig();
    void ExitApp();
}
