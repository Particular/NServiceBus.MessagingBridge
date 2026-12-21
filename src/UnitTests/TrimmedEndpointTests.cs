#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

[TestFixture]
public class TrimmedEndpointTests
{
    [Test]
    [CancelAfter(600_000)]
    public async Task Bridge_publishes_trimmed_and_forwards_messages(CancellationToken cancellationToken = default)
    {
        var artifacts = Path.Combine(Path.GetTempPath(), "nservicebus-bridge-trimmed-tests", Guid.NewGuid().ToString("N"));
        var publishOutput = Path.Combine(artifacts, "published");
        try
        {
            var publishResult = await RunProcess("dotnet",
                ["publish", SampleProject, "-c", "Release", "--artifacts-path", artifacts, "-p:GeneratePackageOnBuild=false", "-p:TreatWarningsAsErrors=false", "-o", publishOutput, "--nologo"],
                cancellationToken);

            Assert.That(publishResult.ExitCode, Is.Zero, $"Publish failed:{Environment.NewLine}{publishResult.Output}");

            Assert.That(publishResult.Output, Does.Contain("Optimizing assemblies for size"), "ILLink did not run.");
            PublishWarnings.AssertNoWarnings(publishResult.Output);

            var runtimeConfig = await File.ReadAllTextAsync(Path.Combine(publishOutput, "TrimmedEndpoint.runtimeconfig.json"), cancellationToken);
            Assert.That(runtimeConfig, Does.Contain("\"NServiceBus.MessagingBridge.EnableCustomCheckScanning\": false"), "Custom check scanning must be disabled in trimmed applications.");

            var runResult = await RunProcess(SampleExecutable(publishOutput), [], cancellationToken);

            AssertSampleSucceeded(runResult, "Trimmed bridge failed");
        }
        finally
        {
            DeleteDirectory(artifacts);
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

        var artifacts = Path.Combine(Path.GetTempPath(), "nservicebus-bridge-aot-tests", Guid.NewGuid().ToString("N"));
        var publishOutput = Path.Combine(artifacts, "published");
        try
        {
            var publishResult = await RunProcess("dotnet",
                ["publish", SampleProject, "-c", "Release", "--artifacts-path", artifacts, "-p:GeneratePackageOnBuild=false", "-p:RunAotValidation=true", "-p:TreatWarningsAsErrors=false", "-r", runtimeIdentifier, "-o", publishOutput, "--nologo"],
                cancellationToken);

            Assert.That(publishResult.ExitCode, Is.Zero, $"NativeAOT publish failed:{Environment.NewLine}{publishResult.Output}");

            Assert.That(publishResult.Output, Does.Contain("Generating native code"), "Native compilation did not run.");
            PublishWarnings.AssertNoBridgeWarnings(publishResult.Output);

            // The sample source must not rely on dynamic code: any IL2026/IL3050 at the sample's own call sites
            // or in the code generated into it would indicate an intercepted registration fell back to reflection,
            // keeps members annotated with RequiresUnreferencedCode, or that a bridge API used by the sample does.
            var sampleAotWarnings = PublishWarnings.FindConsumerWarnings(publishResult.Output, SampleDirectory, "IL2026", "IL3050");
            var generatedAotWarnings = PublishWarnings.FindConsumerWarnings(publishResult.Output, Path.Combine(artifacts, "obj", "TrimmedEndpoint"), "IL2026", "IL3050");
            Assert.That(sampleAotWarnings.Concat(generatedAotWarnings), Is.Empty, "IL2026/IL3050 warnings were emitted for the sample source, including generated code. Interception of AddMessageType/AddHandler may have failed, generated registrations keep members annotated with RequiresUnreferencedCode, or a bridge API used by the sample requires dynamic code.");

            var runResult = await RunProcess(SampleExecutable(publishOutput), [], cancellationToken);

            AssertSampleSucceeded(runResult, "NativeAOT bridge failed");
        }
        finally
        {
            DeleteDirectory(artifacts);
        }
    }

    static string SampleProject => Path.GetFullPath(Path.Combine(
        TestContext.CurrentContext.TestDirectory,
        "..", "..", "..", "..",
        "TrimmedEndpoint",
        "TrimmedEndpoint.csproj"));

    // CI builds map source paths below the repository root to /_/.
    const string SampleDirectory = "/src/TrimmedEndpoint";

    static void AssertSampleSucceeded(ProcessResult runResult, string failureMessage)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(runResult.ExitCode, Is.Zero, $"{failureMessage}:{Environment.NewLine}{runResult.Output}");
            Assert.That(runResult.Output, Does.Contain("SEND-SUCCESS"));
            Assert.That(runResult.Output, Does.Contain("REPLY-SUCCESS"));
            Assert.That(runResult.Output, Does.Contain("PUBLISH-STRING-REGISTRATION-SUCCESS"));
            Assert.That(runResult.Output, Does.Contain("PUBLISH-TYPE-REGISTRATION-SUCCESS"));
            Assert.That(runResult.Output, Does.Contain("PUBLISH-NAME-ONLY-SUCCESS"));
            Assert.That(runResult.Output, Does.Contain("HEARTBEAT-SUCCESS"));
            Assert.That(runResult.Output, Does.Contain("CUSTOM-CHECK-SUCCESS"));
            Assert.That(runResult.Output, Does.Contain("TRIM-VALIDATION-SUCCESS"));
            // Proves the sample exercised the name-only subscription rather than resolving every registered event.
            Assert.That(runResult.Output, Does.Contain("'ExternalEvent, ExternalContracts, Version=1.0.0.0'").And.Contain("subscribes by name only"));
        }
    }

    static string SampleExecutable(string publishOutput) =>
        Path.Combine(publishOutput, OperatingSystem.IsWindows() ? "TrimmedEndpoint.exe" : "TrimmedEndpoint");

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
        // The warning checks parse the English diagnostic text.
        startInfo.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en-US";
        // Build servers started by the publish inherit the redirected pipes and would block reading them to the end.
        startInfo.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        startInfo.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";
        startInfo.Environment["UseSharedCompilation"] = "false";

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
