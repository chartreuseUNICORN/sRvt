using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using sRvt.Addin;
using sRvt.Capture.Project;
using sRvt.Serialization;

namespace sRvt.Reflection.Tests;

/// <summary>Capture Document for a family, and that it takes a person through the same steps as for a project.</summary>
public sealed class FamilyCaptureFlowTests : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "sRvt-family-" + Guid.NewGuid().ToString("N"))).FullName;
    private readonly List<string> _steps = new();
    private string _text = "";

    private string Target => Path.Combine(_folder, "out.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static FamilyReference Door() => new() { FamilyName = "Door: 1/2", Parameters = { new ParameterDef { Name = "Width" } } };

    private T Step<T>(string name, T result)
    {
        _steps.Add(name + (File.Exists(Target) ? " (file is there)" : ""));
        return result;
    }

    private void Show(string instruction, string text)
    {
        _steps.Add(instruction);
        _text = text;
    }

    private bool Family(Func<CaptureScope?, FamilyReference>? read = null, Func<string?>? save = null, CaptureChoices? choices = null) =>
        new FamilyCaptureFlow(
            () => Step("choose", choices ?? new CaptureChoices { Projects = false, Families = true }),
            scope => Step("read", 0) == 0 ? (read ?? (_ => Door()))(scope) : null!,
            name => Step("save", save is null ? Target : save()),
            Show).Run();

    private bool Project(Func<DocumentCapture>? read = null, Func<string?>? save = null, CaptureChoices? choices = null) =>
        new ProjectCaptureFlow(
            () => Step("choose", choices ?? new CaptureChoices()),
            (ScopeManifest _, NodeSpool nodes, CancellationToken _, out List<string> failures) =>
            {
                failures = new List<string>();
                Step("read", 0);
                return SpooledCapture.Of(read is null
                    ? new DocumentCapture
                    {
                        Source = "Tower", RevitVersion = "2024", ScopeManifestHash = new string('a', 64),
                        CapturedUtc = new DateTime(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc)
                    }
                    : read(), nodes);
            },
            _ => Step("save", save is null ? Target : save()),
            Show, _folder).Run();

    private (List<string> Steps, string Text, bool Written) Of(Func<bool> run)
    {
        _steps.Clear();
        _text = "";
        File.Delete(Target);
        bool written = run();
        return (_steps.ToList(), _text, written);
    }

    /// <summary>The names at the left of a report, in order, without what counts the contents.</summary>
    private static IEnumerable<string> Names(string report) => report.Split('\n')
        .Where(l => l.StartsWith("  ", StringComparison.Ordinal) && l.Length > 14).Select(l => l.Substring(2, 12).Trim())
        .Where(n => n is not ("nodes" or "parameters" or "types" or "elements" or "time limit"));

    [Fact]
    public void A_family_and_a_project_take_the_same_steps_to_the_same_report()
    {
        var family = Of(() => Family());
        var project = Of(() => Project());

        family.Steps.Should().Equal("choose", "read", "save", "Captured");
        project.Steps.Should().Equal(family.Steps);
        family.Written.Should().Be(project.Written).And.BeTrue();
        Names(family.Text).Should().Equal("kind", "source", "read", "geometry", "bytes");
        Names(project.Text).Should().Equal(Names(family.Text));
    }

    [Fact]
    public void They_stop_at_the_same_place_with_the_same_words()
    {
        var family = Of(() => Family(save: () => null));
        family.Steps.Should().Equal("choose", "read", "save");
        family.Written.Should().BeFalse();
        Of(() => Project(save: () => null)).Steps.Should().Equal(family.Steps);

        family = Of(() => Family(_ => throw new InvalidOperationException("broken")));
        family.Steps.Should().Equal("choose", "read", "Capture failed");
        family.Text.Should().Contain("Nothing was written").And.Contain("broken");
        Of(() => Project(() => throw new InvalidOperationException("broken"))).Steps.Should().Equal(family.Steps);

        string file = Path.Combine(_folder, "file");
        File.WriteAllText(file, "");
        string below = Path.Combine(file, "out.json"); // cannot be written
        family = Of(() => Family(save: () => below));
        family.Steps.Should().Equal("choose", "read", "save", "Write failed");
        Of(() => Project(save: () => below)).Steps.Should().Equal(family.Steps);

        family = Of(() => Family(choices: new CaptureChoices { Projects = false, Families = true, Subject = CaptureSubject.Classes }));
        family.Steps.Should().Equal("choose", "Nothing was captured");
        Of(() => Project(choices: new CaptureChoices { Subject = CaptureSubject.Classes })).Steps.Should().Equal(family.Steps);
    }

    [Fact]
    public void A_capture_that_does_not_read_back_is_refused_before_anyone_is_asked_where_to_save()
    {
        // JSON has no such number.
        var family = Of(() => Family(_ =>
        {
            FamilyReference door = Door();
            door.Types.Add(new FamilyTypeSnapshot { Name = "A", Values = { ["Width"] = new ParameterValue { AsDouble = double.NaN } } });
            return door;
        }));

        family.Steps.Take(2).Should().Equal("choose", "read");
        family.Steps.Should().NotContain("save");
        family.Written.Should().BeFalse();
        File.Exists(Target).Should().BeFalse();
    }

    [Fact]
    public void The_file_has_what_was_chosen_and_the_bytes_of_every_other_writer()
    {
        CaptureScope? asked = null;
        FamilyReference door = Door();

        Of(() => Family(scope =>
        {
            asked = scope;
            door.Scope = scope;
            return door;
        }, choices: new CaptureChoices { Projects = false, Families = true, Shapes = GeometryLevel.None })).Written.Should().BeTrue();

        asked!.Geometry.Should().Be(GeometryLevels.None);
        File.ReadAllText(Target).Should().Be(CanonicalJson.Serialize(door));
    }
}
