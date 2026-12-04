using NUnit.Framework;

[assembly: GooglePubSubTest]
[assembly: Parallelizable(ParallelScope.Fixtures)]

public partial class TestSuiteConfiguration
{
    public IConfigureTransportTestExecution CreateTransportConfiguration() => new ConfigureGooglePubSubTransportTestExecution();
}
