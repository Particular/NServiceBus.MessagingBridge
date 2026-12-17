using System;
using System.Linq;
using System.Threading;
using NServiceBus.AcceptanceTesting;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

public class BridgeAcceptanceTest
{
    [SetUp]
    public void SetUp() =>
        NServiceBus.AcceptanceTesting.Customization.Conventions.EndpointNamingConvention = t =>
        {
            if (string.IsNullOrWhiteSpace(t.FullName))
            {
                throw new InvalidOperationException($"The type {nameof(t)} has no fullname to work with.");
            }

            var classAndEndpoint = t.FullName.Split('.').Last();

            var testName = classAndEndpoint.Split('+').First();

            var endpointBuilder = classAndEndpoint.Split('+').Last();

            testName = Thread.CurrentThread.CurrentCulture.TextInfo.ToTitleCase(testName);

            testName = testName.Replace("_", "");

            return testName + "." + endpointBuilder;
        };

    [TearDown]
    public void TearDown()
    {
        var resultState = TestExecutionContext.CurrentContext.CurrentResult.ResultState;
        if ((resultState != ResultState.Failure && resultState != ResultState.Error) ||
            !TestExecutionContext.CurrentContext.TryGetRunDescriptor(out var runDescriptor))
        {
            return;
        }

        var scenarioContext = runDescriptor.ScenarioContext;

        TestContext.Out.WriteLine(string.Empty);
        TestContext.Out.WriteLine($"Log entries (log level: {scenarioContext.LogLevel}):");
        TestContext.Out.WriteLine("--- Start log entries ---------------------------------------------------");
        foreach (var logEntry in scenarioContext.Logs)
        {
            TestContext.Out.WriteLine($"{logEntry.Timestamp:T} {logEntry.Level} {logEntry.Endpoint ?? TestContext.CurrentContext.Test.Name}: {logEntry.Message}");
        }
        TestContext.Out.WriteLine("--- End log entries ---------------------------------------------------");
    }
}