using System;
using System.Threading.Tasks;
using Google.Api.Gax;
using NServiceBus;
using NServiceBus.AcceptanceTesting.Support;

public class ConfigureGooglePubSubTransportTestExecution : IConfigureTransportTestExecution
{
    static readonly string ProjectId = Environment.GetEnvironmentVariable("GOOGLE_CLOUD_PROJECT");

    string namePrefix;

    public Task Configure(string endpointName, EndpointConfiguration endpointConfiguration, RunSettings runSettings, PublisherMetadata publisherMetadata)
    {
        endpointConfiguration.UseTransport(CreateTransport());
        return Task.CompletedTask;
    }

    // Don't need to return the cleanup function here; all the topics/subscriptions are cleaned up
    // in the bridge transport cleanup call, and doubling it up here means Pub/Sub tries to delete
    // the same resources twice in rapid succession. Both calls share a prefix - see NamePrefixGenerator.
    public Task Cleanup() => Task.CompletedTask;

    public BridgeTransport Configure(PublisherMetadata publisherMetadata) => CreateTransport().ToTestableBridge();

    public Task Cleanup(BridgeTransport bridgeTransport) => GooglePubSubCleanup.DeleteAllResourcesWithPrefix(ProjectId, namePrefix);

    GooglePubSubTransport CreateTransport()
    {
        namePrefix = NamePrefixGenerator.GetNamePrefix();

        return new GooglePubSubTransport(new GooglePubSubTransportOptions
        {
            ProjectId = ProjectId,
            ResourceNamePrefix = namePrefix,
            // Opts in to PUBSUB_EMULATOR_HOST, since a local run may point these tests at the emulator.
            EmulatorDetection = EmulatorDetection.EmulatorOrProduction
        });
    }
}
