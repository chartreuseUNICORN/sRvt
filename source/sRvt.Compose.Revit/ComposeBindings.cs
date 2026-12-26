using System.Collections.Generic;
using sRvt.Reflection.Binding;

namespace sRvt.Compose.Revit;

/// <summary>What reflection cannot find out about the objects that elements are created from, as data. See <see cref="BindingCatalog"/>.</summary>
internal static class ComposeBindings
{
    private const string Db = "Autodesk.Revit.DB.";

    /// <summary>Its argument is the id of the parameter; <see cref="DocumentExecutor"/> makes the value provider from that.</summary>
    private const string RuleParameter = "GetRuleParameter";

    public static BindingCatalog Create()
    {
        var catalog = new BindingCatalog();
        catalog.Aliases[Db + "ElementParameterFilter"] = new Dictionary<string, string> { ["filterRules"] = "GetRules" };
        catalog.Aliases[Db + "FilterValueRule"] = new Dictionary<string, string> { ["valueProvider"] = RuleParameter };

        // The constructor without arguments makes a solid fill, which loses its name as soon as it gets grids (seen in
        // Revit 2024, with all 43 fill patterns of a sample; this one kept everything).
        catalog.Aliases[Db + "FillPattern"] = new Dictionary<string, string> { ["orientation"] = "HostOrientation" };
        catalog.Pinned[Db + "FillPattern"] = ".ctor(name,target,orientation)";
        return catalog;
    }
}
