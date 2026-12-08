namespace SharpVision.Cli;

/// What to extract.
public enum ExtractTarget
{
    Full,
    Csv,
    Icons,
    Maps,
    Loading,
    Sound,
    Diff,
    DumpSeString,
    DumpSubrow,
    DumpScd,
    DumpScdSkips,
    DumpLangTime,
}

/// Which icon resolutions to export.
public enum IconKind
{
    Both,
    Normal,
    Hd,
}

/// Which music sources to extract for the `sound` command.
public enum SoundSource
{
    All,
    Bgm,
    Orchestrion,
}

/// Parsed command-line options. The CLI is command-based:
///   SharpVision [sqpackPath] &lt;command&gt; [options]
/// With no command, the program runs the interactive menu instead.
public sealed class AppOptions
{
    public const int DefaultIconStart = 1;
    // Default upper bound. The path format (ui/icon/{id/1000:D3}000/{id:D6}.tex)
    // can address up to 999999, but icons currently top out around ~251700 (KR
    // client; global may be slightly higher). 259999 covers that with headroom and
    // keeps the progress meaningful (no huge empty tail). Use --range to go higher.
    public const int DefaultIconEnd = 259999;

    /// Highest addressable icon id: the path format writes the id as 6 digits.
    public const int MaxIconId = 999999;

    public string SqpackPath = string.Empty;
    public ExtractTarget Target;
    public bool Overwrite;
    public int IconStart = DefaultIconStart;
    public int IconEnd = DefaultIconEnd;
    public IconKind IconKind = IconKind.Both;
    public SoundSource SoundSource = SoundSource.All;
    public string? DumpSheet;

    /// `diff` operands: either two explicit output folders (DiffOld/DiffNew) or a
    /// single region (DiffRegion) whose latest two version folders are compared.
    public string? DiffOld;
    public string? DiffNew;
    public string? DiffRegion;

    /// Language codes to extract sheets for (null = all available). Only affects
    /// csv; icons/maps/loading are language-neutral.
    public List<string>? Languages;

    /// Sheet names to extract (null = all). Only valid for csv; names are checked
    /// against the client's sheet list once the sqpack is loaded.
    public List<string>? Sheets;

    /// Pre-read language probe from the interactive picker (null for the CLI path).
    /// Carried so detection can reuse the already-loaded sqpack index.
    public LanguageDetection.Probe? LanguageProbe;

    /// True when built by the interactive menu (lets the disk-space pre-flight prompt
    /// to continue; the CLI path warns and proceeds without blocking).
    public bool Interactive;

    public enum ParseResult { Parsed, Menu, Help, Error }

    private static readonly Dictionary<string, ExtractTarget> Commands = new(StringComparer.OrdinalIgnoreCase)
    {
        ["full"] = ExtractTarget.Full,
        ["csv"] = ExtractTarget.Csv,
        ["icons"] = ExtractTarget.Icons,
        ["maps"] = ExtractTarget.Maps,
        ["loading"] = ExtractTarget.Loading,
        ["sound"] = ExtractTarget.Sound,
    };

    /// Parses arguments. Returns:
    ///   Parsed - run with <paramref name="options"/>;
    ///   Menu   - no command given, run the interactive menu (options.SqpackPath
    ///            holds an explicit preset path, or empty to auto-detect);
    ///   Help   - printed usage on request (exit 0);
    ///   Error  - printed an error/usage for a bad invocation (exit non-zero).
    public static ParseResult Parse(string[] args, out AppOptions options)
    {
        options = new AppOptions();

        if (HasFlag(args, "-h") || HasFlag(args, "--help"))
        {
            PrintUsage();
            return ParseResult.Help;
        }

        var tokens = new List<string>(args);

        // Optional leading sqpack path (anything that isn't a flag or a command).
        string? pathArg = null;
        if (tokens.Count > 0 && !tokens[0].StartsWith('-')
            && !Commands.ContainsKey(tokens[0])
            && !tokens[0].Equals("dump", StringComparison.OrdinalIgnoreCase)
            && !tokens[0].Equals("diff", StringComparison.OrdinalIgnoreCase))
        {
            pathArg = tokens[0];
            tokens.RemoveAt(0);
        }

        string? command = tokens.Count > 0 ? tokens[0] : null;

        // `auto` / `auto:<region>` stands in for a path (see AutoPath); a real folder
        // that happens to be named "auto" still wins.
        bool autoPath = pathArg != null && AutoPath.IsAutoSpec(pathArg) && !Directory.Exists(pathArg);

        // No command -> interactive menu (carry any explicit path as a preset). Plain
        // `auto` is what the menu does anyway; `auto:<region>` presets that client.
        if (command == null)
        {
            if (autoPath && pathArg!.Equals("auto", StringComparison.OrdinalIgnoreCase))
                pathArg = null;
            else if (autoPath)
            {
                if (AutoPath.Resolve(pathArg!) is not { } preset)
                    return ParseResult.Error;
                pathArg = preset.Path;
                options.LanguageProbe = preset.Probe; // reused by the menu (no second load)
            }
            else if (pathArg != null && !Directory.Exists(pathArg))
            {
                // Most likely a mistyped command (`cvs`) or path; don't open the menu
                // on it and then exit 0.
                Style.Error($"'{pathArg}' is neither a command nor an existing folder.");
                Console.WriteLine("Run with --help for the commands, or with no arguments for the interactive menu.");
                return ParseResult.Error;
            }
            options.SqpackPath = pathArg ?? string.Empty;
            return ParseResult.Menu;
        }
        tokens.RemoveAt(0);

        // diff compares two already-extracted output folders; it needs no sqpack path.
        if (command.Equals("diff", StringComparison.OrdinalIgnoreCase))
            return ParseDiff(tokens, options);

        if (autoPath)
        {
            if (AutoPath.Resolve(pathArg!) is not { } resolved)
                return ParseResult.Error;
            pathArg = resolved.Path;
            options.LanguageProbe = resolved.Probe;
        }

        // A non-interactive command requires a sqpack path (explicit or `auto`).
        if (string.IsNullOrWhiteSpace(pathArg))
        {
            Style.Error("No sqpack path provided.");
            Console.WriteLine("Pass the sqpack folder as the first argument, e.g.:");
            Console.WriteLine("  SharpVision \"C:\\...\\game\\sqpack\" full");
            Console.WriteLine("  SharpVision auto full          (auto-detect; auto:korean etc. to pick a region)");
            Console.WriteLine("Or run with no command for the interactive menu (auto-detects installations).");
            return ParseResult.Error;
        }
        if (!Directory.Exists(pathArg))
        {
            Style.Error($"sqpack path does not exist: '{pathArg}'.");
            return ParseResult.Error;
        }
        // Accept the install root or its game folder too, like the menu does.
        options.SqpackPath = GamePathFinder.ToSqpack(pathArg) ?? pathArg;

        options.Overwrite = HasFlag(tokens, "--overwrite") || HasFlag(tokens, "--force");

        if (command.Equals("dump", StringComparison.OrdinalIgnoreCase))
        {
            if (TryGetOptionValue(tokens, "--lang", out var dumpLangs))
                options.Languages = SplitList(dumpLangs).Select(s => s.ToLowerInvariant()).ToList();
            return ParseDump(tokens, options);
        }

        if (!Commands.TryGetValue(command, out var target))
        {
            Style.Error($"Unknown command: '{command}'.");
            PrintUsage();
            return ParseResult.Error;
        }
        options.Target = target;

        if (HasFlag(tokens, "--sheets") && target != ExtractTarget.Csv)
        {
            Style.Error("--sheets is only valid with the csv command.");
            return ParseResult.Error;
        }

        // From here on, anything the command doesn't take is an error, not ignored.
        var (flags, valued) = CommandOptions(target);
        if (!CheckTokens(tokens, command.ToLowerInvariant(), flags, valued))
            return ParseResult.Error;

        if (TryGetOptionValue(tokens, "--lang", out var langCsv))
        {
            options.Languages = SplitList(langCsv).Select(s => s.ToLowerInvariant()).ToList();
            var unknownLangs = options.Languages.Where(c => !LanguageDetection.CandidateCodes.Contains(c)).ToList();
            if (options.Languages.Count == 0 || unknownLangs.Count > 0)
            {
                Style.Error($"Invalid --lang value '{langCsv}'. Codes: {string.Join(" ", LanguageDetection.CandidateCodes)}");
                return ParseResult.Error;
            }
        }

        if (HasFlag(tokens, "--sheets"))
        {
            if (!TryGetOptionValue(tokens, "--sheets", out var sheetCsv) || sheetCsv.StartsWith('-'))
            {
                Style.Error("--sheets needs a comma-separated list of sheet names, e.g. --sheets Action,Status.");
                return ParseResult.Error;
            }
            options.Sheets = SplitList(sheetCsv)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (options.Sheets.Count == 0)
            {
                Style.Error("--sheets needs at least one sheet name.");
                return ParseResult.Error;
            }
        }

        if (target is ExtractTarget.Icons or ExtractTarget.Full && !ParseIconRange(tokens, options))
            return ParseResult.Error;

        if (target == ExtractTarget.Sound)
        {
            bool bgm = HasFlag(tokens, "--bgm");
            bool orch = HasFlag(tokens, "--orchestrion");
            options.SoundSource = bgm == orch ? SoundSource.All : bgm ? SoundSource.Bgm : SoundSource.Orchestrion;
        }

        return ParseResult.Parsed;
    }

    // Options each command takes: flags, and options followed by a value.
    private static (string[] Flags, string[] Valued) CommandOptions(ExtractTarget target)
    {
        string[] flags = { "--overwrite", "--force" };
        string[] valued = { "--lang" };
        return target switch
        {
            ExtractTarget.Csv => (flags, [.. valued, "--sheets"]),
            ExtractTarget.Icons or ExtractTarget.Full =>
                ([.. flags, "--normal-only", "--hd-only"], [.. valued, "--range", "--chunk", "--index"]),
            ExtractTarget.Sound => ([.. flags, "--bgm", "--orchestrion"], valued),
            _ => (flags, valued), // maps, loading
        };
    }

    // Rejects an unknown option, a stray argument, or a value-taking option without a
    // value, so a typo fails the run instead of silently doing something else (e.g.
    // `csv --sheet Action` would otherwise extract every sheet and exit 0).
    private static bool CheckTokens(List<string> tokens, string command, string[] flags, string[] valued)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            string t = tokens[i];
            if (flags.Contains(t, StringComparer.OrdinalIgnoreCase))
                continue;
            if (valued.Contains(t, StringComparer.OrdinalIgnoreCase))
            {
                if (i + 1 >= tokens.Count || tokens[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    Style.Error($"{t} needs a value.");
                    return false;
                }
                i++;
                continue;
            }
            Style.Error(t.StartsWith('-')
                ? $"Unknown option for {command}: '{t}'."
                : $"Unexpected argument for {command}: '{t}'.");
            Console.WriteLine("Run with --help for the options each command takes.");
            return false;
        }
        return true;
    }

    private static IEnumerable<string> SplitList(string csv) =>
        csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static ParseResult ParseDiff(List<string> tokens, AppOptions options)
    {
        options.Target = ExtractTarget.Diff;

        // diff takes only folders/a region; an option here would be read as a folder.
        if (tokens.Count > 2 || tokens.Any(t => t.StartsWith('-')))
        {
            Style.Error("diff takes no options: diff <oldDir> <newDir>  |  diff <region>.");
            return ParseResult.Error;
        }

        if (tokens.Count == 0)
        {
            Console.WriteLine("Usage: diff <oldDir> <newDir>   |   diff <region>");
            Console.WriteLine("  Two folders: compare those extracted outputs.");
            Console.WriteLine("  One region (e.g. korean): compare the latest two versions under output/<region>/.");
            return ParseResult.Error;
        }

        if (tokens.Count == 1)
        {
            options.DiffRegion = tokens[0];
            return ParseResult.Parsed;
        }

        options.DiffOld = tokens[0];
        options.DiffNew = tokens[1];
        return ParseResult.Parsed;
    }

    private static ParseResult ParseDump(List<string> tokens, AppOptions options)
    {
        // "scdskips" scans the music sheets and needs no further argument.
        if (tokens.Count >= 1 && tokens[0].Equals("scdskips", StringComparison.OrdinalIgnoreCase))
        {
            options.Target = ExtractTarget.DumpScdSkips;
            return ParseResult.Parsed;
        }

        // "langtime" measures how long it takes to read the language list from the
        // sqpack (no further argument).
        if (tokens.Count >= 1 && tokens[0].Equals("langtime", StringComparison.OrdinalIgnoreCase))
        {
            options.Target = ExtractTarget.DumpLangTime;
            return ParseResult.Parsed;
        }

        if (tokens.Count < 2)
        {
            Console.WriteLine("Usage: dump <sestring|subrow|scd> <SheetName|filePath>  |  dump scdskips");
            return ParseResult.Error;
        }

        ExtractTarget? kind = tokens[0].ToLowerInvariant() switch
        {
            "sestring" => ExtractTarget.DumpSeString,
            "subrow" => ExtractTarget.DumpSubrow,
            "scd" => ExtractTarget.DumpScd,
            _ => null,
        };
        if (kind == null)
        {
            Style.Error($"Unknown dump kind: '{tokens[0]}'. Use 'sestring', 'subrow', 'scd', 'scdskips' or 'langtime'.");
            return ParseResult.Error;
        }
        options.Target = kind.Value;

        options.DumpSheet = tokens[1];
        return ParseResult.Parsed;
    }

    private static bool ParseIconRange(List<string> tokens, AppOptions options)
    {
        bool normalOnly = HasFlag(tokens, "--normal-only");
        bool hdOnly = HasFlag(tokens, "--hd-only");
        if (normalOnly && hdOnly)
        {
            Style.Error("Use only one of --normal-only / --hd-only.");
            return false;
        }
        options.IconKind = normalOnly ? IconKind.Normal : hdOnly ? IconKind.Hd : IconKind.Both;

        if (TryGetOptionValue(tokens, "--range", out var range))
        {
            if (!TryParseRange(range, out options.IconStart, out options.IconEnd))
            {
                Style.Error($"Invalid --range value '{range}'. Expected <start-end>.");
                return false;
            }
        }

        bool hasChunk = TryGetOptionValue(tokens, "--chunk", out var chunkRaw);
        bool hasIndex = TryGetOptionValue(tokens, "--index", out var indexRaw);
        if (hasChunk != hasIndex)
        {
            Style.Error("--chunk and --index must be given together.");
            return false;
        }
        if (hasChunk)
        {
            if (!int.TryParse(chunkRaw, out var chunkSize) || !int.TryParse(indexRaw, out var chunkIndex))
            {
                Style.Error($"--chunk and --index need integers (got '{chunkRaw}', '{indexRaw}').");
                return false;
            }
            if (chunkSize <= 0 || chunkIndex < 0)
            {
                Style.Error("--chunk must be > 0 and --index must be >= 0.");
                return false;
            }

            long start = options.IconStart + (long)chunkSize * chunkIndex;
            if (start > options.IconEnd)
            {
                Style.Error($"Chunk index {chunkIndex} is outside the range {options.IconStart}-{options.IconEnd}.");
                return false;
            }
            options.IconStart = (int)start;
            options.IconEnd = (int)Math.Min(options.IconEnd, start + chunkSize - 1);
        }

        if (options.IconStart < 1 || options.IconEnd < options.IconStart || options.IconEnd > MaxIconId)
        {
            Style.Error($"Invalid icon range {options.IconStart}-{options.IconEnd} (ids are 1-{MaxIconId}).");
            return false;
        }
        return true;
    }

    public static void PrintUsage()
    {
        Style.Heading("Usage: SharpVision <sqpackPath> <command> [options]");
        Console.WriteLine("  Run with no arguments for the interactive menu (auto-detects installations).");
        Console.WriteLine("  sqpackPath is required for non-interactive commands. Instead of a path, give");
        Console.WriteLine("  auto (first detected install, last used first) or auto:<region> to pick a client:");
        Console.WriteLine($"  {string.Join(", ", Region.KnownSlugs.Select(r => "auto:" + r))}.");
        Console.WriteLine();
        Style.Heading("Commands:");
        Console.WriteLine("  full       Extract everything (csv + maps + loading + all icons + sound).");
        Console.WriteLine("  csv        Extract Excel sheets to CSV. Options: --sheets <names> (comma-separated,");
        Console.WriteLine("             e.g. Action,Status; default: all). Unknown names are an error.");
        Console.WriteLine("  icons      Extract icons. Options: --range <a-b> | --chunk <n> --index <k>,");
        Console.WriteLine("             --normal-only | --hd-only (default: both resolutions).");
        Console.WriteLine("  maps       Extract map images.");
        Console.WriteLine("  loading    Extract loading-screen images.");
        Console.WriteLine("  sound      Extract music (.ogg; .wav for HCA tracks). Options: --bgm | --orchestrion");
        Console.WriteLine("             (default: both).");
        Console.WriteLine("  diff <oldDir> <newDir> | diff <region>   Compare two extracted outputs");
        Console.WriteLine("             (added/removed/changed files; row-level detail for CSV). No sqpack path.");
        Console.WriteLine("  dump <sestring|subrow> <Sheet> | dump scd <file.scd> | dump scdskips | dump langtime");
        Console.WriteLine("             Diagnostics.");
        Console.WriteLine();
        Style.Heading("Options:");
        Console.WriteLine("  --overwrite      Re-extract files that already exist (default: skip existing).");
        Console.WriteLine("                   --force is an alias.");
        Console.WriteLine("  --lang <codes>   Sheet languages, comma-separated (e.g. en or en,ja). Default: all.");
        Console.WriteLine($"                   Codes: {string.Join(" ", LanguageDetection.CandidateCodes)}");
        Console.WriteLine("  Unknown options or stray arguments are an error.");
        Console.WriteLine();
        Style.Heading("Exit codes:");
        Console.WriteLine("  0  success");
        Console.WriteLine("  1  could not run (bad arguments, path, or unknown/missing --sheets), or out of disk");
        Console.WriteLine("  2  finished, but some items failed to export (logged above); output is incomplete");
    }

    private static bool HasFlag(IReadOnlyList<string> args, string name)
    {
        for (int i = 0; i < args.Count; i++)
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private static bool TryGetOptionValue(IReadOnlyList<string> args, string optionName, out string value)
    {
        value = string.Empty;
        for (int i = 0; i < args.Count - 1; i++)
        {
            if (string.Equals(args[i], optionName, StringComparison.OrdinalIgnoreCase))
            {
                value = args[i + 1];
                return true;
            }
        }
        return false;
    }

    private static bool TryParseRange(string range, out int start, out int end)
    {
        start = 0;
        end = 0;
        var parts = range.Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 2 && int.TryParse(parts[0], out start) && int.TryParse(parts[1], out end);
    }
}
