using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.Shell;

[assembly: AssemblyTitle("CodexVsix")]
[assembly: AssemblyDescription("Codex tool window for Visual Studio")]
[assembly: AssemblyConfiguration("")]
[assembly: AssemblyCompany("Martin Martinsson")]
[assembly: AssemblyProduct("Codex Workbench for Visual Studio")]
[assembly: AssemblyCopyright("Copyright © 2026 Rodrigo Jager")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]
[assembly: ComVisible(false)]
[assembly: InternalsVisibleTo("CodexVsix.Tests")]
[assembly: ProvideCodeBase(AssemblyName = "CodexForVisualStudio", CodeBase = "$PackageFolder$\\CodexForVisualStudio.dll")]
