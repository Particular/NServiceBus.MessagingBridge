#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

[TestFixture]
public partial class TrimmedEndpointTests
{
    [Test]
    [CancelAfter(600_000)]
    public async Task Bridge_publishes_trimmed_and_forwards_messages(CancellationToken cancellationToken = default)
    {
        var publishOutput = Path.Combine(Path.GetTempPath(), "nservicebus-bridge-trimmed-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var publishResult = await RunProcess("dotnet",
                ["publish", SampleProject, "-c", "Release", "-p:TreatWarningsAsErrors=false", "-o", publishOutput, "--nologo"],
                cancellationToken);

            Assert.That(publishResult.ExitCode, Is.Zero, $"Publish failed:{Environment.NewLine}{publishResult.Output}");

            // The AddMessageType and AddHandler calls in the sample are intercepted by source generators. If they
            // were not intercepted, the RequiresUnreferencedCode fallback would surface as IL2026 trim warnings at
            // the sample's own call sites, as would bridge APIs that require unreferenced code.
            var sampleTrimWarnings = FindWarnings(publishResult.Output, SampleDirectory, "IL2026");
            Assert.That(sampleTrimWarnings, Is.Empty, "IL2026 warnings were emitted for the sample source, including generated code. Interception of AddMessageType/AddHandler may have failed, generated registrations keep members annotated with RequiresUnreferencedCode, or a bridge API used by the sample requires unreferenced code.");

            var bridgeTrimWarnings = FindWarnings(publishResult.Output, BridgeDirectory, "IL2026", "IL2057");
            Assert.That(bridgeTrimWarnings, Is.Empty, "Trim warnings were emitted for the bridge sources.");

            var runtimeConfig = await File.ReadAllTextAsync(Path.Combine(publishOutput, "TrimmedEndpoint.runtimeconfig.json"), cancellationToken);
            Assert.That(runtimeConfig, Does.Contain("\"NServiceBus.MessagingBridge.EnableCustomCheckScanning\": false"), "Custom check scanning must be disabled in trimmed applications.");

            var runResult = await RunProcess(SampleExecutable(publishOutput), [], cancellationToken);

            AssertSampleSucceeded(runResult, "Trimmed bridge failed");
        }
        finally
        {
            DeleteDirectory(publishOutput);
        }
    }

    [Test]
    // NativeAOT publish on a cold cache can take substantially longer than a trimmed publish.
    [CancelAfter(1_200_000)]
    public async Task Bridge_publishes_and_runs_with_native_aot(CancellationToken cancellationToken = default)
    {
        if (RuntimeIdentifierForCurrentPlatform() is not { } runtimeIdentifier)
        {
            Assert.Ignore("NativeAOT is not supported on this platform/architecture.");
            return;
        }

        var publishOutput = Path.Combine(Path.GetTempPath(), "nservicebus-bridge-aot-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var publishResult = await RunProcess("dotnet",
                ["publish", SampleProject, "-c", "Release", "-p:RunAotValidation=true", "-p:TreatWarningsAsErrors=false", "-r", runtimeIdentifier, "-o", publishOutput, "--nologo"],
                cancellationToken);

            Assert.That(publishResult.ExitCode, Is.Zero, $"NativeAOT publish failed:{Environment.NewLine}{publishResult.Output}");

            // The sample source must not rely on dynamic code: any IL2026/IL3050 at the sample's own call sites
            // or in the code generated into it would indicate an intercepted registration fell back to reflection,
            // keeps members annotated with RequiresUnreferencedCode, or that a bridge API used by the sample does.
            var sampleAotWarnings = FindWarnings(publishResult.Output, SampleDirectory, "IL2026", "IL3050");
            Assert.That(sampleAotWarnings, Is.Empty, "IL2026/IL3050 warnings were emitted for the sample source, including generated code. Interception of AddMessageType/AddHandler may have failed, generated registrations keep members annotated with RequiresUnreferencedCode, or a bridge API used by the sample requires dynamic code.");

            var bridgeAotWarnings = FindWarnings(publishResult.Output, BridgeDirectory, "IL2026", "IL2057", "IL3050");
            Assert.That(bridgeAotWarnings, Is.Empty, "Trim or AOT warnings were emitted for the bridge sources.");

            var runResult = await RunProcess(SampleExecutable(publishOutput), [], cancellationToken);

            AssertSampleSucceeded(runResult, "NativeAOT bridge failed");
        }
        finally
        {
            DeleteDirectory(publishOutput);
        }
    }

    static string SampleProject => Path.GetFullPath(Path.Combine(
        TestContext.CurrentContext.TestDirectory,
        "..", "..", "..", "..",
        "TrimmedEndpoint",
        "TrimmedEndpoint.csproj"));

    static string SampleDirectory => Path.GetDirectoryName(SampleProject)! + Path.DirectorySeparatorChar;

    static string BridgeDirectory => Path.GetFullPath(Path.Combine(SampleDirectory, "..", "NServiceBus.MessagingBridge")) + Path.DirectorySeparatorChar;

    static void AssertSampleSucceeded(ProcessResult runResult, string failureMessage)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(runResult.ExitCode, Is.Zero, $"{failureMessage}:{Environment.NewLine}{runResult.Output}");
            Assert.That(runResult.Output, Does.Contain("TRIM-VALIDATION-SUCCESS"));
            // Proves the sample exercised the name-only subscription rather than resolving every registered event.
            Assert.That(runResult.Output, Does.Contain("'ExternalEvent, ExternalContracts, Version=1.0.0.0'").And.Contain("subscribes by name only"));
        }
    }

    static string SampleExecutable(string publishOutput) =>
        Path.Combine(publishOutput, OperatingSystem.IsWindows() ? "TrimmedEndpoint.exe" : "TrimmedEndpoint");

    // Warnings carry the path of the file they are attributed to, for example Program.cs or a generated file under
    // the project's obj folder. Only warnings attributed to files under the given directory are returned.
    static string[] FindWarnings(string publishOutput, string directory, params string[] warningCodes) =>
        [.. publishOutput.Split(Environment.NewLine)
            .Where(line => warningCodes.Any(line.Contains))
            .Where(line => WarningFilePath().Match(line) is { Success: true } match &&
                           match.Groups["path"].Value.StartsWith(directory, StringComparison.OrdinalIgnoreCase))
            .Distinct()];

    [GeneratedRegex(@"^\s*(?<path>.+?)\(\d+(,\d+)*\): ")]
    private static partial Regex WarningFilePath();

    static string? RuntimeIdentifierForCurrentPlatform()
    {
        string? architecture = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            Architecture.X86 or Architecture.Arm or Architecture.Wasm or Architecture.S390x or Architecture.LoongArch64
                or Architecture.Armv6 or Architecture.Ppc64le or Architecture.RiscV64 => null,
            _ => null
        };

        return architecture switch
        {
            null => null,
            _ when OperatingSystem.IsWindows() => $"win-{architecture}",
            _ when OperatingSystem.IsLinux() => $"linux-{architecture}",
            _ when OperatingSystem.IsMacOS() => $"osx-{architecture}",
            _ => null
        };
    }

    static async Task<ProcessResult> RunProcess(string fileName, IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(fileName, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        using var process = Process.Start(startInfo)!;

        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);

        await process.WaitForExitAsync(cancellationToken);

        return new ProcessResult(process.ExitCode, $"{await outputTask}{Environment.NewLine}{await errorTask}");
    }

    static void DeleteDirectory(string path)
    {
        try
        {
            Directory.Delete(path, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // best-effort cleanup
        }
    }

    sealed record ProcessResult(int ExitCode, string Output);
}
