using System.Reflection;
using System.Xml.Linq;

namespace Tapdeck.Core.Tests;

/// <summary>
/// Guards the rule that Tapdeck.Core stays free of NAudio, WPF and the other Tapdeck projects.
/// The compiled-assembly check only sees references the code actually uses, so the project-file
/// check is what protects the boundary while the assembly is still small.
/// </summary>
public class ArchitectureTests
{
    private static readonly string[] ForbiddenAssemblyPrefixes =
    [
        "NAudio",
        "PresentationFramework",
        "PresentationCore",
        "WindowsBase",
        "System.Xaml",
        "System.Windows.Forms",
        "CommunityToolkit",
        "Tapdeck.Audio",
        "Tapdeck.App",
    ];

    [Fact]
    public void Compiled_assembly_references_no_naudio_wpf_or_other_tapdeck_assemblies()
    {
        var assembly = Assembly.Load("Tapdeck.Core");

        var offending = assembly.GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .Where(name => ForbiddenAssemblyPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.Empty(offending);
    }

    [Fact]
    public void Project_file_has_no_references_no_wpf_and_is_platform_neutral()
    {
        var project = XDocument.Load(RepoPaths.Combine("src", "Tapdeck.Core", "Tapdeck.Core.csproj")).Root!;

        Assert.Empty(project.Descendants("ProjectReference"));
        Assert.Empty(project.Descendants("PackageReference"));

        Assert.DoesNotContain(project.Descendants("UseWPF"), e => IsTrue(e.Value));
        Assert.DoesNotContain(project.Descendants("UseWindowsForms"), e => IsTrue(e.Value));

        var targetFramework = project.Descendants("TargetFramework").Single().Value;
        Assert.DoesNotContain("-windows", targetFramework, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsTrue(string value) => value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
}
