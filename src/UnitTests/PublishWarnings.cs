#nullable enable

using System;
using System.Linq;
using System.Text.RegularExpressions;
using NServiceBus;
using NUnit.Framework;

static partial class PublishWarnings
{
    public static void AssertNoWarnings(string output) =>
        Assert.That(FindWarnings(output), Is.Empty, "The publish emitted IL warnings.");

    public static string[] FindWarnings(string output) =>
        Find(output, line => WarningCode().IsMatch(line) && !IsTemporarilyAllowedCoreWarning(line));

    public static void AssertNoBridgeWarnings(string output) =>
        Assert.That(FindBridgeWarnings(output), Is.Empty, "The bridge emitted trim or Native AOT warnings.");

    public static string[] FindBridgeWarnings(string output) => Find(output, IsBridgeWarning);

    // Matches the directory anywhere in the path, because CI maps repository paths to /_/ and macOS can report /var as /private/var.
    public static string[] FindConsumerWarnings(string output, string projectDirectory, params string[] warningCodes)
    {
        var directory = NormalizePath(projectDirectory).TrimEnd('/') + "/";
        return Find(output, line =>
        {
            var file = WarningFilePath().Match(line);
            var warning = WarningCode().Match(line);
            return file.Success && warning.Success && warningCodes.Contains(warning.Groups["code"].Value, StringComparer.OrdinalIgnoreCase)
                && NormalizePath(file.Groups["path"].Value).Contains(directory, StringComparison.OrdinalIgnoreCase);
        });
    }

    // The referenced Core alpha does not contain https://github.com/Particular/NServiceBus/pull/8115, which removes these warnings.
    static bool IsTemporarilyAllowedCoreWarning(string line) =>
        CoreWarning().IsMatch(line) && !IsBridgeWarning(line) &&
        WarningCode().Match(line).Groups["code"].Value is "IL2057" or "IL2110";

    // ILLink can report a member without a source location, and the bridge declares most of its types in Core's namespace.
    static bool IsBridgeWarning(string line) =>
        BridgeWarning().IsMatch(line) || (WarningCode().IsMatch(line) && !WarningFilePath().IsMatch(line) && BridgeTypeName.IsMatch(line));

    static string[] Find(string output, Func<string, bool> isWarning) => [.. Lines(output).Where(isWarning).Distinct()];

    static string[] Lines(string output) => output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

    static string NormalizePath(string path) => path.Replace('\\', '/');

    static readonly Regex BridgeTypeName = new($@"(?<![\w.])(?:{BridgeTypeNames()})(?=[.(<`':,>\s]|$)", RegexOptions.Compiled);

    // ILLink displays nested types with a dot and may omit the generic arity.
    static string BridgeTypeNames() => string.Join("|", typeof(BridgeConfiguration).Assembly.GetTypes()
        .Where(type => !type.Name.Contains('<') && type.Namespace?.StartsWith("System.") != true && type.Namespace?.StartsWith("Microsoft.") != true)
        .Select(type => Regex.Escape(type.FullName!.Replace('+', '.').Split('`')[0]))
        .Distinct()
        .OrderByDescending(name => name.Length));

    [GeneratedRegex(@"warning (?<code>IL\d{4}):", RegexOptions.IgnoreCase)]
    private static partial Regex WarningCode();

    [GeneratedRegex(@"^\s*(?<path>.+?)\(\d+(,\d+)*\): ")]
    private static partial Regex WarningFilePath();

    [GeneratedRegex("""
        (?:
            (?:[/\\]src[/\\]NServiceBus\.MessagingBridge[/\\]|\bNServiceBus\.MessagingBridge\.dll\b) .*? warning\s IL[23]\d{3}:
          | warning\s IL[23]\d{3}: .*? Assembly\s 'NServiceBus\.MessagingBridge'
        )
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex BridgeWarning();

    // Copied from Core's PublishWarnings: ILLink can report a Core member without a source location or attribute it to a source package.
    [GeneratedRegex("""
        (?:
            (?:\bNServiceBus\.Core(?:[/\\]|\.dll\b)|fastexpressioncompiler\.internal\.src|particular\.licensing\.sources)
            .*? warning\s IL[23]\d{3}:
          | ^\s* (?:NServiceBus\.|FastExpressionCompiler\.|Particular\.Licensing\.) .*? :\s*
            (?:(?:Trim|AOT)\s analysis\s)? warning\s IL[23]\d{3}:
          | warning\s IL[23]\d{3}: \s* (?:(?:Method|Field|Type)\s+'?)?
            (?:NServiceBus\.|FastExpressionCompiler\.|Particular\.Licensing\.|Assembly\s 'NServiceBus\.Core')
        )
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex CoreWarning();
}
