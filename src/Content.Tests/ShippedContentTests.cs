using System.Text.RegularExpressions;

namespace SantasWorkshop.Content.Tests;

/// <summary>
/// Runs the renderer over the repository's real markdown files — the ones the landing
/// page will actually serve. These are the tests that catch a broken link or a dropped
/// section in our own documentation, not just in the renderer.
/// </summary>
public sealed class ShippedContentTests
{
    private static readonly ContentCatalog Catalog = RepoFiles.Catalog();
    private static readonly MarkdownRenderer Renderer = RepoFiles.Renderer();

    // Rendered once; many tests read the same pages.
    private static readonly Dictionary<string, RenderedPage> Rendered =
        Catalog.Pages.ToDictionary(p => p.Route, p => Renderer.Render(RepoFiles.Read(p.SourcePath), p.SourcePath));

    public static TheoryData<string> Routes() => new(Catalog.Pages.Select(p => p.Route));

    private static ContentPage Page(string route)
    {
        Assert.True(Catalog.TryGetByRoute(route, out var page));
        return page;
    }

    // ---- the files exist ------------------------------------------------------------

    [Theory, MemberData(nameof(Routes))]
    public void Every_page_the_site_serves_has_a_source_file(string route)
    {
        var page = Page(route);

        Assert.True(RepoFiles.Exists(page.SourcePath), $"{route} is served from {page.SourcePath}, which does not exist.");
    }

    [Fact]
    public void Every_written_part_ships_both_a_readme_and_solutions()
    {
        var written = RepoFiles.WrittenParts();

        Assert.NotEmpty(written);

        foreach (var part in written)
        {
            Assert.True(RepoFiles.Exists($"{part.Folder}/README.md"), $"Part {part.Id} is Available but has no README.md.");
            Assert.True(RepoFiles.Exists($"{part.Folder}/SOLUTIONS.md"),
                $"Part {part.Id} has a README but no SOLUTIONS.md. Releasing it would link to a page that doesn't exist.");
        }
    }

    // ---- links ----------------------------------------------------------------------

    [Theory, MemberData(nameof(Routes))]
    public void No_link_is_blocked(string route)
    {
        var blocked = Rendered[route].Links.Where(l => l.Kind == LinkKind.Blocked).Select(l => l.Original);

        Assert.Empty(blocked);
    }

    [Theory, MemberData(nameof(Routes))]
    public void Every_link_into_the_repository_points_at_something_that_exists(string route)
    {
        var missing = Rendered[route].Links
            .Where(l => l.Kind is LinkKind.GitHub or LinkKind.Site && l.RepoPath is not null)
            .Where(l => !RepoFiles.Exists(l.RepoPath!))
            .Select(l => $"{l.Original}  →  {l.RepoPath}");

        Assert.Empty(missing);
    }

    [Theory, MemberData(nameof(Routes))]
    public void Every_link_to_a_heading_lands_on_a_heading_that_exists(string route)
    {
        var broken = new List<string>();

        foreach (var link in Rendered[route].Links.Where(l => l.Kind is LinkKind.Fragment or LinkKind.Site))
        {
            var hash = link.Resolved.IndexOf('#');
            if (hash < 0) continue;

            var targetRoute = link.Resolved[..hash];
            var fragment = link.Resolved[(hash + 1)..];

            if (!Rendered.TryGetValue(targetRoute, out var target)) continue;
            if (!target.HeadingIds.Contains(fragment))
                broken.Add($"{link.Original}  →  no heading '{fragment}' on {targetRoute}");
        }

        Assert.Empty(broken);
    }

    // ---- structure ------------------------------------------------------------------

    [Theory, MemberData(nameof(Routes))]
    public void Heading_ids_are_unique(string route)
    {
        var ids = Rendered[route].HeadingIds;

        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Theory, MemberData(nameof(Routes))]
    public void Every_page_has_a_title(string route)
    {
        Assert.False(string.IsNullOrWhiteSpace(Rendered[route].Title));
    }

    [Theory, MemberData(nameof(Routes))]
    public void Rendering_keeps_every_details_block(string route)
    {
        // The collapsible blocks are how solutions and "legacy SQL" asides are written.
        // If the pipeline ever swallowed one, learners would silently lose content.
        var source = RepoFiles.Read(Page(route).SourcePath);
        var expected = Regex.Matches(source, @"^\s*<details[ >]", RegexOptions.Multiline).Count;
        var actual = Regex.Matches(Rendered[route].Html, "<details[ >]").Count;

        Assert.Equal(expected, actual);
    }

    [Theory, MemberData(nameof(Routes))]
    public void Rendering_keeps_every_code_block(string route)
    {
        var source = RepoFiles.Read(Page(route).SourcePath);
        // A fence can open straight after a list marker ("6. ```bash") or sit inside a blockquote
        // ("> ```js"), so allow for either.
        var expected = Regex.Matches(source, @"^\s*(?:>\s*)*(?:\d+[.)]\s+|[-*+]\s+)?```", RegexOptions.Multiline).Count / 2;
        var actual = Regex.Matches(Rendered[route].Html, "<pre><code").Count;

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Part_1_has_all_twelve_steps_in_its_table_of_contents()
    {
        var steps = Rendered["parts/1"].Toc
            .Where(t => t.Level == 3)
            .Select(t => Regex.Match(t.Text, @"^Step (\d+) —"))
            .Where(m => m.Success)
            .Select(m => int.Parse(m.Groups[1].Value))
            .ToList();

        Assert.Equal(Enumerable.Range(1, 12), steps);
    }

    [Fact]
    public void Part_2_has_all_nine_steps_in_its_table_of_contents()
    {
        var steps = Rendered["parts/2"].Toc
            .Where(t => t.Level == 3)
            .Select(t => Regex.Match(t.Text, @"^Step (\d+) —"))
            .Where(m => m.Success)
            .Select(m => int.Parse(m.Groups[1].Value))
            .ToList();

        Assert.Equal(Enumerable.Range(1, 9), steps);
    }

    [Fact]
    public void Part_2_solutions_has_all_nine_solutions()
    {
        Assert.Equal(9, Regex.Matches(Rendered["parts/2/solutions"].Html, @"<summary><b>Step (\d+) —").Count);
    }

    [Fact]
    public void Part_3A_has_all_ten_steps_in_its_table_of_contents_and_all_ten_solutions()
    {
        var steps = Rendered["parts/3A"].Toc
            .Where(t => t.Level == 3)
            .Select(t => Regex.Match(t.Text, @"^Step (\d+) —"))
            .Where(m => m.Success)
            .Select(m => int.Parse(m.Groups[1].Value))
            .ToList();

        Assert.Equal(Enumerable.Range(1, 10), steps);
        Assert.Equal(10, Regex.Matches(Rendered["parts/3A/solutions"].Html, @"<summary><b>Step (\d+) —").Count);
    }

    [Fact]
    public void Part_3A_teaches_the_decimal128_trap_where_a_reader_cannot_miss_it()
    {
        // The trap is the thing most likely to cost a learner an afternoon, so it must stay prominent:
        // a warning before the story ends, its own section, and the step where it bites.
        var readme = RepoFiles.Read("part3a-search/README.md");
        var firstScreen = readme[..readme.IndexOf("## The story", StringComparison.Ordinal)];

        Assert.Contains("Decimal128", firstScreen);
        Assert.Contains("## The trap: MongoDB Search can't see Decimal128", readme);
        Assert.Contains("### Step 6 — Fix the elf's price filter", readme);
        Assert.Contains("Decimal128", readme[readme.IndexOf("### Step 5", StringComparison.Ordinal)..readme.IndexOf("### Step 6", StringComparison.Ordinal)]);
        Assert.Contains("Decimal128", readme[readme.IndexOf("## Badge checklist", StringComparison.Ordinal)..readme.IndexOf("## 📋 From C# to the badge", StringComparison.Ordinal)]);
    }

    [Fact]
    public void Part_3B_has_all_eight_steps_in_its_table_of_contents_and_all_eight_solutions()
    {
        var steps = Rendered["parts/3B"].Toc
            .Where(t => t.Level == 3)
            .Select(t => Regex.Match(t.Text, @"^Step (\d+) —"))
            .Where(m => m.Success)
            .Select(m => int.Parse(m.Groups[1].Value))
            .ToList();

        Assert.Equal(Enumerable.Range(1, 8), steps);
        Assert.Equal(8, Regex.Matches(Rendered["parts/3B/solutions"].Html, @"<summary><b>Step (\d+) —").Count);
    }

    [Fact]
    public void Part_3B_has_all_four_stretch_steps_and_all_four_stretch_solutions()
    {
        var stretch = Rendered["parts/3B"].Toc
            .Select(t => Regex.Match(t.Text, @"^Stretch S(\d+) —")).Where(m => m.Success)
            .Select(m => int.Parse(m.Groups[1].Value)).ToList();

        Assert.Equal(Enumerable.Range(1, 4), stretch);
        Assert.Equal(4, Regex.Matches(Rendered["parts/3B/solutions"].Html, @"<summary><b>Stretch S(\d+) —").Count);
    }

    [Fact]
    public void Part_3B_says_which_stretch_objectives_are_built_and_which_are_only_taught()
    {
        // The stretch checklist is honest about what was run. Losing the legend would turn "taught" into "claimed".
        var readme = RepoFiles.Read("part3b-vector-search/README.md");
        var checklist = readme[readme.IndexOf("### Stretch badge checklist", StringComparison.Ordinal)..readme.IndexOf("## 🚀 Level up", StringComparison.Ordinal)];

        Assert.Contains("📖", checklist);
        Assert.Contains("🛠️", checklist);
        Assert.Contains("not run here", checklist);
    }

    [Fact]
    public void Part_3B_teaches_the_dimensions_trap_where_a_reader_cannot_miss_it()
    {
        // Atlas builds a vector index with the wrong numDimensions and reports it ready. That silent
        // failure must stay prominent: a warning above the story, its own section, and the step where it bites.
        var readme = RepoFiles.Read("part3b-vector-search/README.md");
        var firstScreen = readme[..readme.IndexOf("## The story", StringComparison.Ordinal)];

        Assert.Contains("trap", firstScreen);
        Assert.Contains("## The trap: the number of dimensions", readme);
        Assert.Contains("### Step 4 — Fix the elf's index", readme);
        Assert.Contains("trap", readme[readme.IndexOf("### Step 4", StringComparison.Ordinal)..readme.IndexOf("### Step 5", StringComparison.Ordinal)]);
        Assert.Contains("trap", readme[readme.IndexOf("## Badge checklist", StringComparison.Ordinal)..readme.IndexOf("## 📋 From C# to the badge", StringComparison.Ordinal)]);
    }

    [Fact]
    public void Part_4A_has_all_nine_steps_in_its_table_of_contents_and_all_nine_solutions()
    {
        var steps = Rendered["parts/4A"].Toc
            .Where(t => t.Level == 3)
            .Select(t => Regex.Match(t.Text, @"^Step (\d+) —"))
            .Where(m => m.Success)
            .Select(m => int.Parse(m.Groups[1].Value))
            .ToList();

        Assert.Equal(Enumerable.Range(1, 9), steps);
        Assert.Equal(9, Regex.Matches(Rendered["parts/4A/solutions"].Html, @"<summary><b>Step (\d+) —").Count);
    }

    [Fact]
    public void Part_4A_leaves_no_unfilled_measurement_markers_in_its_readme()
    {
        // Numbers that depend on the real vectors are written in after they are measured. A marker left behind would ship a gap.
        Assert.DoesNotContain("TODO-MEASURE", RepoFiles.Read("part4a-rag/README.md"));
    }

    [Fact]
    public void Part_4A_warns_up_front_that_vector_search_always_answers_and_names_both_models()
    {
        // The two things that fail quietly in RAG: a search that always returns its nearest neighbours however poor,
        // and a chunk cut in half. And the objective "a generator separate from the embedding model" has to be said, not implied.
        var readme = RepoFiles.Read("part4a-rag/README.md");
        var firstScreen = readme[..readme.IndexOf("## The story", StringComparison.Ordinal)];

        Assert.Contains("always returns something", firstScreen);
        Assert.Contains("## What is RAG?", readme);
        Assert.Contains("### Two models, on purpose", readme);
        Assert.Contains("IEmbedder", readme);
        Assert.Contains("IChatClient", readme);
        Assert.Contains("relevance bar", readme[readme.IndexOf("### Step 8", StringComparison.Ordinal)..readme.IndexOf("### Step 9", StringComparison.Ordinal)]);
    }

    [Fact]
    public void Part_4B_has_all_nine_steps_in_its_table_of_contents_and_all_nine_solutions()
    {
        var steps = Rendered["parts/4B"].Toc
            .Where(t => t.Level == 3)
            .Select(t => Regex.Match(t.Text, @"^Step (\d+) —"))
            .Where(m => m.Success)
            .Select(m => int.Parse(m.Groups[1].Value))
            .ToList();

        Assert.Equal(Enumerable.Range(1, 9), steps);
        Assert.Equal(9, Regex.Matches(Rendered["parts/4B/solutions"].Html, @"<summary><b>Step (\d+) —").Count);
    }

    [Fact]
    public void Part_4B_warns_up_front_about_the_two_quiet_failures_and_says_long_term_memory_is_not_built()
    {
        // A loop with no limit, and a window that cuts a tool call from its result, both fail quietly. They must stay prominent,
        // and "long-term memory is explained, not built" has to be said, not implied.
        var readme = RepoFiles.Read("part4b-agent/README.md");
        var firstScreen = readme[..readme.IndexOf("## The story", StringComparison.Ordinal)];

        Assert.Contains("no natural end", firstScreen);
        Assert.Contains("no call before it", firstScreen);
        Assert.Contains("### Step 5", readme);
        Assert.Contains("turn limit", readme[readme.IndexOf("## Badge checklist", StringComparison.Ordinal)..readme.IndexOf("## 📋 From C# to the badge", StringComparison.Ordinal)]);
        Assert.Contains("not built", readme[readme.IndexOf("### Memory: short-term and long-term", StringComparison.Ordinal)..readme.IndexOf("## The data", StringComparison.Ordinal)]);
    }

    [Fact]
    public void Part_4B_explains_the_cycle_and_bridges_it_to_langgraph()
    {
        // Objective 5 is "cyclical graphs", and the badges may be framed around LangGraph: the bridge has to be in the README.
        var readme = RepoFiles.Read("part4b-agent/README.md");

        Assert.Contains("### The cycle", readme);
        Assert.Contains("LangGraph", readme);
        Assert.Contains("conditional edge", readme);
        Assert.Contains("cyclical", readme);
    }

    [Fact]
    public void Part_1_readme_shows_the_whole_method_body_for_every_step()
    {
        // Part 1's README says each step shows the WHOLE method, so a learner can paste it in. That is only true while every line of
        // each solution appears in that step's C# snippets: it had quietly stopped being true for the last line of Steps 6 to 8.
        static string Tidy(string line) => Regex.Replace(line.Trim(), @"\s+", " ");
        static IEnumerable<string> Lines(string code) =>
            code.Split('\n').Select(Tidy).Where(l => l.Length > 0 && !l.StartsWith("//") && l is not ("{" or "}"));

        var readme = RepoFiles.Read("part1-inventory/README.md");
        var solutions = RepoFiles.Read("part1-inventory/SOLUTIONS.md");
        var missing = new List<string>();

        foreach (var block in Regex.Matches(solutions, @"<details>(.*?)</details>", RegexOptions.Singleline).Select(m => m.Groups[1].Value))
        {
            var step = Regex.Match(block, @"<summary><b>Step (\d+)");
            var code = Regex.Match(block, @"```csharp\n(.*?)```", RegexOptions.Singleline);
            if (!step.Success || !code.Success) continue;

            // The solution's body: everything after its signature line.
            var body = Lines(string.Join('\n', code.Groups[1].Value.Split('\n').Skip(1))).ToList();

            var number = int.Parse(step.Groups[1].Value);
            var section = Regex.Match(readme, $@"^### Step {number} .*?(?=^### Step {number + 1} |^## )", RegexOptions.Singleline | RegexOptions.Multiline).Value;
            var shown = Regex.Matches(section, @"```csharp\n(.*?)```", RegexOptions.Singleline)
                .Select(m => m.Groups[1].Value).Where(c => !c.Contains('❌')).SelectMany(Lines).ToHashSet();

            missing.AddRange(body.Where(l => !shown.Contains(l)).Select(l => $"Step {number}: {l}"));
        }

        Assert.True(missing.Count == 0, "These solution lines are missing from Part 1's README snippets:\n  " + string.Join("\n  ", missing));
    }

    [Theory]
    [InlineData("part2-ledger", 2)]   // a fix: move one line, so the README shows the three stages
    [InlineData("part3a-search", 5)]  // the learner builds the index definition from the plan table, so the README shows its shape
    [InlineData("part3b-vector-search", 2, 4, 7)]  // the formulas, the index in shell syntax and the raw HTTP request: the C# is the exercise
    public void Readme_shows_the_whole_method_body_for_every_step_it_asks_you_to_write(string part, params int[] exemptSteps)
    {
        // Same promise as Part 1: paste it in and run the tests. It had quietly stopped being true after the pipeline or the
        // query, before the line that runs it and returns the result (Part 2 Steps 4 to 7, Part 3A Steps 3 to 9).
        static string Tidy(string line) => Regex.Replace(line.Trim(), @"\s+", " ");
        static IEnumerable<string> Lines(string code) =>
            code.Split('\n').Select(Tidy).Where(l => l.Length > 0 && !l.StartsWith("//") && l is not ("{" or "}"));

        var readme = RepoFiles.Read($"{part}/README.md");
        var solutions = RepoFiles.Read($"{part}/SOLUTIONS.md");
        var missing = new List<string>();

        foreach (var block in Regex.Matches(solutions, @"<details>(.*?)</details>", RegexOptions.Singleline).Select(m => m.Groups[1].Value))
        {
            var step = Regex.Match(block, @"<summary><b>Step (\d+)");
            var code = Regex.Match(block, @"```csharp\n(.*?)```", RegexOptions.Singleline);
            if (!step.Success || !code.Success || exemptSteps.Contains(int.Parse(step.Groups[1].Value))) continue;

            var body = Lines(string.Join('\n', code.Groups[1].Value.Split('\n').Skip(1))).ToList();

            var number = int.Parse(step.Groups[1].Value);
            var section = Regex.Match(readme, $@"^### Step {number} .*?(?=^### Step {number + 1} |^## )", RegexOptions.Singleline | RegexOptions.Multiline).Value;
            var shown = Regex.Matches(section, @"```csharp\n(.*?)```", RegexOptions.Singleline)
                .Select(m => m.Groups[1].Value).SelectMany(Lines).ToHashSet();

            missing.AddRange(body.Where(l => !shown.Contains(l)).Select(l => $"Step {number}: {l}"));
        }

        Assert.True(missing.Count == 0, $"These solution lines are missing from {part}'s README snippets:\n  " + string.Join("\n  ", missing));
    }

    [Theory]
    [InlineData("part2-ledger/README.md")]
    [InlineData("part2-ledger/SOLUTIONS.md")]
    public void Part_2_every_step_has_a_LINQ_version_or_says_why_not(string file)
    {
        // The LINQ alternative was on Step 3 only, with typed builders on two others. Every step now has the same treatment:
        // a "same thing in LINQ" block, or a "LINQ?" note that says why there isn't one.
        var text = RepoFiles.Read(file);
        var stepPattern = file.EndsWith("README.md", StringComparison.Ordinal)
            ? @"^### Step (\d+) .*?(?=^### Step \d+ |^## )"
            : @"<summary><b>Step (\d+) .*?</details>";
        var gaps = new List<string>();

        var steps = Regex.Matches(text, stepPattern, RegexOptions.Singleline | RegexOptions.Multiline);
        Assert.Equal(9, steps.Count);

        foreach (Match step in steps)
        {
            var hasLinq = step.Value.Contains("AsQueryable()") || step.Value.Contains("**LINQ?**") || step.Value.Contains("> **LINQ?**");
            if (!hasLinq) gaps.Add("Step " + step.Groups[1].Value);
        }

        Assert.True(gaps.Count == 0, $"{file} has no LINQ version, or LINQ? note, for: " + string.Join(", ", gaps));
        Assert.DoesNotContain("typed builders", text);
    }

    [Fact]
    public void Our_own_words_say_MongoDB_Search_not_Atlas_Search()
    {
        // Search and Vector Search are no longer Atlas-only, so the workshop's own prose uses "MongoDB Search" and "MongoDB Vector
        // Search". The old names survive only where they are quoted or are a real label: the badge's wording of an objective, the
        // Atlas UI button, and the one-line "a name you may meet" notes that say the name changed.
        string[] allowed =
        [
            "Define Atlas Search",                    // badge objective, exactly as the badge words it
            "Atlas Vector Search RAG architecture",   // badge objective
            "Go to Atlas Search",                     // the Atlas UI button
            "launched as",                            // the "a name you may meet" notes
        ];

        var files = new List<string> { "README.md", "LandingPage/wwwroot/appsettings.json", "LandingPage/wwwroot/index.html" };
        files.AddRange(Directory.GetFiles(Path.Combine(RepoFiles.Root, "docs"), "*.md").Select(f => "docs/" + Path.GetFileName(f)));
        files.AddRange(Directory.GetFiles(Path.Combine(RepoFiles.Root, "LandingPage", "Pages"), "*.razor").Select(f => "LandingPage/Pages/" + Path.GetFileName(f)));

        foreach (var dir in Directory.GetDirectories(RepoFiles.Root, "part*").Select(Path.GetFileName))
        {
            files.Add($"{dir}/README.md");
            files.Add($"{dir}/SOLUTIONS.md");
            foreach (var sub in new[] { "Starter", "Tests" })
                files.AddRange(Directory.GetFiles(Path.Combine(RepoFiles.Root, dir!, sub), "*.cs").Select(f => $"{dir}/{sub}/{Path.GetFileName(f)}"));
        }

        var offenders = new List<string>();
        foreach (var file in files.Where(RepoFiles.Exists))
            foreach (var (line, number) in RepoFiles.Read(file).Split('\n').Select((l, i) => (l, i + 1)))
                if (Regex.IsMatch(line, "Atlas (Vector )?Search") && !allowed.Any(line.Contains))
                    offenders.Add($"{file}:{number}: {line.Trim()[..Math.Min(line.Trim().Length, 110)]}");

        Assert.True(offenders.Count == 0, "These still say Atlas (Vector) Search in our own words:\n  " + string.Join("\n  ", offenders));
    }

    [Fact]
    public void Every_step_in_a_readme_has_a_matching_solution()
    {
        // The two files are written separately, so nothing else stops a step being added to one and
        // forgotten in the other. Compares step NUMBERS, so it works for every part, present and future.
        var mismatches = new List<string>();

        foreach (var part in RepoFiles.WrittenParts())
        {
            var inReadme = Rendered[$"parts/{part.Id}"].Toc
                .Select(t => Regex.Match(t.Text, @"^Step (\d+) —")).Where(m => m.Success)
                .Select(m => int.Parse(m.Groups[1].Value)).OrderBy(n => n).ToList();
            var inSolutions = Regex.Matches(Rendered[$"parts/{part.Id}/solutions"].Html, @"<summary><b>Step (\d+) —")
                .Select(m => int.Parse(m.Groups[1].Value)).OrderBy(n => n).ToList();

            if (!inReadme.SequenceEqual(inSolutions))
                mismatches.Add($"Part {part.Id}: README has steps [{string.Join(",", inReadme)}], SOLUTIONS has [{string.Join(",", inSolutions)}]");
        }

        Assert.Empty(mismatches);
    }

    [Fact]
    public void Part_1_solutions_has_all_twelve_solutions()
    {
        // The same file CI extracts the solutions from, so it also guards that extraction.
        var summaries = Regex.Matches(Rendered["parts/1/solutions"].Html, @"<summary><b>Step (\d+) —");

        Assert.Equal(12, summaries.Count);
    }

    [Theory, MemberData(nameof(Routes))]
    public void No_code_span_shows_a_stray_table_escape(string route)
    {
        // A "\\|" visible inside <code> means a table escape leaked through to the reader.
        var leaks = Regex.Matches(Rendered[route].Html, @"<code>[^<]*\\\|[^<]*</code>").Select(m => m.Value);

        Assert.Empty(leaks);
    }

    // ---- nothing hostile has crept into our own files -------------------------------

    [Theory, MemberData(nameof(Routes))]
    public void No_page_contains_live_script_or_event_handlers(string route)
    {
        var html = Rendered[route].Html;

        Assert.DoesNotMatch(new Regex("<script", RegexOptions.IgnoreCase), html);
        Assert.DoesNotMatch(new Regex(@"<[^>]*\son\w+\s*=", RegexOptions.IgnoreCase), html);
        Assert.DoesNotMatch(new Regex(@"(href|src)=""\s*javascript:", RegexOptions.IgnoreCase), html);
    }
}
