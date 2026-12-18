using System.Collections.Generic;
using System.Windows.Media;
using CodexVsix.Services;
using Xunit;

namespace CodexVsix.Tests;

public sealed class CodexVisualStudioThemeTests
{
    [Fact]
    public void CustomThemeColorsReachTheActualCodexSurfaceAndControlTokens()
    {
        var theme = CodexVisualStudioTheme.CreateFromPalette(new Dictionary<string, Color>
        {
            ["--vscode-sideBar-background"] = Color.FromRgb(33, 27, 53),
            ["--vscode-foreground"] = Color.FromRgb(230, 220, 250),
            ["--vscode-input-background"] = Color.FromRgb(51, 48, 82),
            ["--vscode-dropdown-background"] = Color.FromRgb(48, 37, 72),
            ["--vscode-button-background"] = Color.FromRgb(212, 175, 255),
            ["--vscode-button-foreground"] = Color.FromRgb(25, 12, 48),
            ["--vscode-editorHoverWidget-background"] = Color.FromRgb(69, 48, 86),
            ["--vscode-textLink-foreground"] = Color.FromRgb(200, 150, 255)
        });

        Assert.Equal("dark", theme.Variant);
        Assert.Equal("#211B35", theme.Colors["--color-token-bg-primary"]);
        Assert.Equal("#333052", theme.Colors["--color-token-input-background"]);
        Assert.Equal("#302548", theme.Colors["--color-token-dropdown-background"]);
        Assert.Equal("#D4AFFF", theme.Colors["--color-background-button-primary"]);
        Assert.Equal("#190C30", theme.Colors["--color-text-button-primary"]);
        Assert.Equal("#453056", theme.Colors["--vscode-editorHoverWidget-background"]);
        Assert.Equal("#C896FF", theme.Colors["--color-text-accent"]);
        Assert.Contains(".app-theme,.electron-dark,.electron-light", theme.ToCss());
        Assert.Contains("--color-token-input-background:#333052!important", theme.ToCss());
    }

    [Fact]
    public void LightCustomThemeKeepsItsSurfacesAndCorrectsIllegibleText()
    {
        var theme = CodexVisualStudioTheme.CreateFromPalette(new Dictionary<string, Color>
        {
            ["--vscode-sideBar-background"] = Color.FromRgb(233, 228, 213),
            ["--vscode-foreground"] = Color.FromRgb(172, 168, 160),
            ["--vscode-input-background"] = Color.FromRgb(224, 218, 198),
            ["--vscode-input-foreground"] = Color.FromRgb(212, 206, 189),
            ["--vscode-button-background"] = Color.FromRgb(68, 96, 86),
            ["--vscode-button-foreground"] = Color.FromRgb(61, 93, 82)
        });

        Assert.Equal("light", theme.Variant);
        Assert.Equal("#E9E4D5", theme.Colors["--vscode-sideBar-background"]);
        Assert.Equal("#E0DAC6", theme.Colors["--vscode-input-background"]);
        Assert.Equal("#446056", theme.Colors["--vscode-button-background"]);
        AssertContrast(theme, "--vscode-foreground", "--vscode-sideBar-background");
        AssertContrast(theme, "--vscode-input-foreground", "--vscode-input-background");
        AssertContrast(theme, "--vscode-button-foreground", "--vscode-button-background");
        AssertContrast(theme, "--vscode-button-foreground", "--vscode-button-hoverBackground");
    }

    private static void AssertContrast(CodexVisualStudioTheme theme, string foreground, string background)
    {
        var text = (Color)ColorConverter.ConvertFromString(theme.Colors[foreground])!;
        var surface = (Color)ColorConverter.ConvertFromString(theme.Colors[background])!;
        Assert.True(CodexVisualStudioTheme.ContrastRatio(text, surface) >= 4.5d,
            $"Insufficient contrast between {foreground} and {background}");
    }
}
