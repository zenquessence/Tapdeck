using System.Reflection;
using System.Xml.Linq;

namespace Tapdeck.Audio.Tests;

/// <summary>
/// Guards the rule that the audio engine stays independent of the UI and of Tapdeck.Core.
/// The compiled-assembly check only sees references the code actually uses, so the project-file
/// check is what protects the boundary while the assembly is still small.
/// </summary>
public class ArchitectureTests
{
    private static readonly string[] ForbiddenAssemblyPrefixes =
    [
        "PresentationFramework",
        "PresentationCore",
        "WindowsBase",
        "System.Xaml",
        "System.Windows.Forms",
        "CommunityToolkit",
        "Tapdeck.Core",
        "Tapdeck.App",
    ];

    [Fact]
    public void Compiled_assembly_references_no_ui_or_app_assemblies()
    {
        var assembly = Assembly.Load("Tapdeck.Audio");

        var offending = assembly.GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .Where(name => ForbiddenAssemblyPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.Empty(offending);
    }

    [Fact]
    public void Project_file_has_no_project_references_no_wpf_and_only_NAudio_packages()
    {
        var project = XDocument.Load(RepoPaths.Combine("src", "Tapdeck.Audio", "Tapdeck.Audio.csproj")).Root!;

        Assert.Empty(project.Descendants("ProjectReference"));

        var packages = project.Descendants("PackageReference")
            .Select(e => (string?)e.Attribute("Include") ?? string.Empty)
            .ToList();
        Assert.All(packages, name => Assert.StartsWith("NAudio", name, StringComparison.Ordinal));

        Assert.DoesNotContain(project.Descendants("UseWPF"), e => IsTrue(e.Value));
        Assert.DoesNotContain(project.Descendants("UseWindowsForms"), e => IsTrue(e.Value));
    }

    private static bool IsTrue(string value) => value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
}
