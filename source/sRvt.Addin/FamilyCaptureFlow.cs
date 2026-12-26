using System;
using System.Globalization;
using System.IO;
using System.Text;
using sRvt.Compare;
using sRvt.Legacy;
using sRvt.Serialization;

namespace sRvt.Addin;

/// <summary>
/// The family half of Capture Document, in the order of <see cref="ProjectCaptureFlow"/>: choose, read, check, ask where to
/// save, write, report. A person should not have to learn two of them, so a change to the steps, the headings or the
/// report of one belongs in the other too. Free of Revit and of dialogs, like that one.
/// </summary>
/// <remarks>
/// The check is that the text reads back as what was captured, through the reader and the comparison that everyone else
/// uses. It comes before the question where to save, so that a capture that fails leaves no file.
/// </remarks>
internal sealed class FamilyCaptureFlow
{
    private const string FallbackName = "family";

    private readonly Func<CaptureChoices?> _choose;
    private readonly Func<CaptureScope?, FamilyReference> _read;
    private readonly Func<string, string?> _askWhereToSave;
    private readonly Action<string, string> _show;

    /// <param name="choose">Null when the person cancelled.</param>
    /// <param name="read">Reads the document, of what the scope asks for. Null is everything.</param>
    /// <param name="askWhereToSave">From the suggested name without its extension to a path, or null when the person cancelled.</param>
    /// <param name="show">Shows an instruction and a text.</param>
    public FamilyCaptureFlow(Func<CaptureChoices?> choose, Func<CaptureScope?, FamilyReference> read, Func<string, string?> askWhereToSave,
        Action<string, string> show)
    {
        _choose = choose;
        _read = read;
        _askWhereToSave = askWhereToSave;
        _show = show;
    }

    /// <summary>Throws only what <c>choose</c> and <c>show</c> throw.</summary>
    /// <returns>Whether the file was written.</returns>
    public bool Run()
    {
        CaptureChoices? choices = _choose();
        if (choices is null) return false; // cancelled

        if (choices.Problem is { } problem)
        {
            _show("Nothing was captured", problem);
            return false;
        }

        FamilyReference captured;
        string? difference;
        try
        {
            captured = _read(choices.ToFamilyScope());
            difference = Difference(captured);
        }
        catch (Exception ex)
        {
            _show("Capture failed", "The family document could not be captured. Nothing was written.\n\n" + ExceptionText.For(ex));
            return false;
        }

        if (difference is not null)
        {
            _show("Capture incomplete — nothing was written",
                "The family capture did not pass its check, so no file was written: it does not read back as what was captured.\n\n" + difference);
            return false;
        }

        string? path;
        try
        {
            path = _askWhereToSave(ProjectCaptureFlow.SanitizeFileName(captured.FamilyName, FallbackName));
            if (path is null) return false; // cancelled
            CanonicalJson.WriteFile(captured, path);
        }
        catch (Exception ex)
        {
            _show("Write failed", "Capture succeeded but the file could not be written.\n\n" + ExceptionText.For(ex));
            return false;
        }

        _show("Captured", Report(captured, choices, path));
        return true;
    }

    /// <summary>Null when the text of the capture reads back as the capture.</summary>
    private static string? Difference(FamilyReference captured)
    {
        FamilyDiffResult diff = FamilyDiffEngine.Compare(captured, FamRefReader.Read(CanonicalJson.Serialize(captured)));
        if (!diff.HasChanges) return null;

        const int longest = 1500;
        string text = diff.ToDisplayText();
        return text.Length <= longest ? text : text.Substring(0, longest) + "\n… (truncated)";
    }

    private static string Report(FamilyReference captured, CaptureChoices choices, string path)
    {
        var report = new StringBuilder();
        report.AppendLine("Wrote " + path);
        report.AppendLine();
        report.AppendLine("  kind        family");
        report.Append("  source      ").AppendLine(captured.FamilyName ?? "<none>");
        report.Append("  read        ").AppendLine(choices.ScopeText);
        report.Append("  geometry    ").AppendLine(choices.ShapesText);
        report.Append("  parameters  ").AppendLine(Count(captured.Parameters.Count));
        report.Append("  types       ").AppendLine(Count(captured.Types.Count));
        report.Append("  elements    ").AppendLine(Count(captured.Elements.Count));
        report.Append("  bytes       ").AppendLine(new FileInfo(path).Length.ToString(CultureInfo.InvariantCulture));
        report.AppendLine();
        report.AppendLine("Nothing was removed. The file can hold client names, addresses and file paths.");
        report.AppendLine();
        report.AppendLine("The capture reads back as what was captured.");
        report.AppendLine();
        report.Append(Count(captured.Warnings.Count)).AppendLine(" capture warning(s); they are in the file's warnings list.");
        return report.ToString();
    }

    private static string Count(int value) => value.ToString(CultureInfo.InvariantCulture);
}
