using System;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Autodesk.Revit.DB;

namespace sRvt.Compose.Revit;

/// <summary>
/// The factory that takes a document and a name and returns an id: <c>static ElementId Create(Document, string)</c>.
/// In the Revit 2024 reference assembly only <c>Material</c> has one.
/// </summary>
/// <remarks>
/// <para>
/// <c>ElementBinder</c> knows only factories that return the element. It would duplicate another material, which then
/// keeps that one's appearance wherever the captured one cannot be found.
/// </para>
/// <para>
/// It is not in <c>ElementBinder</c> because another add-in may have loaded an older sRvt.Reflection first (Revit 2024
/// and before), and a call of what that one lacks would fail. See docs/LESSONS-LEARNED.md.
/// </para>
/// </remarks>
internal static class NamedFactory
{
    /// <returns>Null when the type has no such factory. Throws what the factory throws.</returns>
    public static ElementId? Create(Type type, Document document, string? name)
    {
        var method = type.GetMethod("Create", BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly, null,
            new[] { typeof(Document), typeof(string) }, null);
        if (method is null || method.ReturnType != typeof(ElementId)) return null;
        if (string.IsNullOrEmpty(name))
            throw new NotSupportedException($"A {type.Name} needs a name, and it has none.");

        try
        {
            return (ElementId?)method.Invoke(null, new object?[] { document, name });
        }
        catch (TargetInvocationException exception) when (exception.InnerException is { } inner)
        {
            ExceptionDispatchInfo.Capture(inner).Throw();
            throw;
        }
    }
}
