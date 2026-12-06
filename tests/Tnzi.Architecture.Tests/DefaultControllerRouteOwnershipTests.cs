using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Tnzi.AspNetCore.Mvc;

namespace Tnzi.Architecture.Tests;

/// <summary>
/// Architecture gate: no two <c>[DefaultController]</c>s of the framework share a route template.
/// </summary>
/// <remarks>
/// Controller replacement groups controllers by route template. A consumer controller registered on a template that does
/// not derive from any default controller of the group replaces the whole group, so a second default controller on a
/// template another one already uses (typically a sub-module adding endpoints under its parent's prefix) loses its endpoints
/// to a replacement that never asked for them. A sub-module that serves endpoints under its parent's template leaves them on
/// the parent's controller, behind a nullable optional service the sub-module registers, answering 501 when it is absent.
/// </remarks>
public class DefaultControllerRouteOwnershipTests
{
    [Fact]
    public void DefaultControllers_NeverShareARouteTemplate()
    {
        ArchitectureModuleGraph.Load();

        var shared = AppDomain.CurrentDomain.GetAssemblies()
            .Where(IsFrameworkAssembly)
            .SelectMany(GetTypesSafe)
            .Where(t => t.IsClass && !t.IsAbstract && t.GetCustomAttribute<DefaultControllerAttribute>(inherit: false) != null)
            .Select(t => (Type: t, Template: t.GetCustomAttributes<RouteAttribute>().FirstOrDefault()?.Template))
            .Where(x => !string.IsNullOrEmpty(x.Template))
            .GroupBy(x => x.Template!, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .ToList();

        shared.ShouldBeEmpty(string.Join(Environment.NewLine, shared.Select(g =>
            $"  [Route(\"{g.Key}\")]: {string.Join(", ", g.Select(x => $"{x.Type.FullName} ({x.Type.Assembly.GetName().Name})"))}")));
    }

    private static bool IsFrameworkAssembly(Assembly a)
    {
        var name = a.GetName().Name;
        return name is not null
            && name.StartsWith("Tnzi.", StringComparison.OrdinalIgnoreCase)
            && !name.EndsWith(".Tests", StringComparison.OrdinalIgnoreCase)
            && !name.EndsWith(".TestBase", StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<Type> GetTypesSafe(Assembly a)
    {
        try
        {
            return a.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(t => t != null)!;
        }
    }
}
