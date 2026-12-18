using System.Globalization;
using System.Linq;
using CodexVsix.Services;
using Xunit;

namespace CodexVsix.Tests;

public sealed class LocalizationServiceTests
{
    [Fact]
    public void ExtensionDefaultOverrideDoesNotChangeTheVisualStudioProcessCulture()
    {
        var currentCulture = CultureInfo.CurrentCulture.Name;
        var currentUiCulture = CultureInfo.CurrentUICulture.Name;
        var defaultCulture = CultureInfo.DefaultThreadCurrentCulture?.Name;
        var defaultUiCulture = CultureInfo.DefaultThreadCurrentUICulture?.Name;

        LocalizationService.SetDefaultLanguageOverride("fr-FR");
        try
        {
            Assert.Equal("fr", new LocalizationService().LanguageTag);
            Assert.Equal(currentCulture, CultureInfo.CurrentCulture.Name);
            Assert.Equal(currentUiCulture, CultureInfo.CurrentUICulture.Name);
            Assert.Equal(defaultCulture, CultureInfo.DefaultThreadCurrentCulture?.Name);
            Assert.Equal(defaultUiCulture, CultureInfo.DefaultThreadCurrentUICulture?.Name);
        }
        finally
        {
            LocalizationService.SetDefaultLanguageOverride(string.Empty);
        }
    }

    [Theory]
    [InlineData("en-US", "active editor")]
    [InlineData("pt-BR", "editor ativo")]
    [InlineData("es-ES", "editor activo")]
    [InlineData("fr-FR", "éditeur actif")]
    [InlineData("de-DE", "aktiver Editor")]
    public void IdeCommandStringsRespectTheLanguageOverride(string language, string expectedActiveEditorLabel)
    {
        var localization = new LocalizationService(language);

        Assert.Equal(expectedActiveEditorLabel, localization.ActiveEditorLabel);
        Assert.False(string.IsNullOrWhiteSpace(localization.SelectCodeOrOpenFileMessage));
        Assert.False(string.IsNullOrWhiteSpace(localization.ImplementWithCodexInstruction));
    }

    [Theory]
    [InlineData("en-US", "Show follow-up suggestions")]
    [InlineData("pt-BR", "Mostrar sugestões de continuidade")]
    [InlineData("es-ES", "Mostrar sugerencias de seguimiento")]
    [InlineData("fr-FR", "Afficher les suggestions de suivi")]
    [InlineData("de-DE", "Folgevorschläge anzeigen")]
    public void FollowUpSuggestionsSettingsRespectTheLanguageOverride(string language, string expectedLabel)
    {
        var localization = new LocalizationService(language);
        Assert.Equal(expectedLabel, localization.ShowFollowUpSuggestionsLabel);
        Assert.False(string.IsNullOrWhiteSpace(localization.ShowFollowUpSuggestionsDescription));
    }

    [Theory]
    [InlineData("en-US", "Use AI for follow-up suggestions")]
    [InlineData("pt-BR", "Usar IA para sugestões de continuidade")]
    [InlineData("es-ES", "Usar IA para sugerencias de seguimiento")]
    [InlineData("fr-FR", "Utiliser l’IA pour les suggestions de suivi")]
    [InlineData("de-DE", "KI für Folgevorschläge verwenden")]
    public void AiFollowUpSuggestionsSettingsRespectTheLanguageOverride(string language, string expectedLabel)
    {
        var localization = new LocalizationService(language);
        Assert.Equal(expectedLabel, localization.UseAiFollowUpSuggestionsLabel);
        Assert.False(string.IsNullOrWhiteSpace(localization.UseAiFollowUpSuggestionsDescription));
    }

    [Fact]
    public void ReasoningOptionsKeepXHighMaxAndUltraAsDistinctValues()
    {
        var options = new LocalizationService("en-US")
            .CreateReasoningOptions(new[] { "low", "xhigh", "max", "ultra" });

        Assert.Equal(new[] { "low", "xhigh", "max", "ultra" }, options.Select(option => option.Value));
        Assert.Equal("Extra high", options.Single(option => option.Value == "xhigh").Label);
        Assert.Equal("Maximum", options.Single(option => option.Value == "max").Label);
        Assert.Equal("Ultra", options.Single(option => option.Value == "ultra").Label);
    }
}
