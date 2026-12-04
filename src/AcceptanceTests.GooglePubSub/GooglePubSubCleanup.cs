using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Google.Api.Gax.ResourceNames;
using Google.Cloud.PubSub.V1;
using NUnit.Framework;

[TestFixture]
public class GooglePubSubCleanup
{
    [Test]
    [Explicit]
    public async Task DeleteAllResourcesUsedForTests()
    {
        var projectId = Environment.GetEnvironmentVariable("GOOGLE_CLOUD_PROJECT");
        await DeleteAllResourcesWithPrefix(projectId, "at");
    }

    public static async Task DeleteAllResourcesWithPrefix(string projectId, string namePrefix)
    {
        var publisher = await new PublisherServiceApiClientBuilder().BuildAsync().ConfigureAwait(false);
        var subscriber = await new SubscriberServiceApiClientBuilder().BuildAsync().ConfigureAwait(false);

        // Deleting a topic does not delete its subscriptions - they become detached instead - so
        // both need deleting independently, same as SQSCleanup does for SNS topics/subscriptions.
        await Task.WhenAll(
            DeleteSubscriptionsWithPrefix(subscriber, projectId, namePrefix),
            DeleteTopicsWithPrefix(publisher, projectId, namePrefix)
        ).ConfigureAwait(false);
    }

    public static async Task DeleteSubscriptionsWithPrefix(SubscriberServiceApiClient subscriber, string projectId, string namePrefix)
    {
        var deletions = new List<Task>();

        await foreach (var subscription in subscriber.ListSubscriptionsAsync(new ProjectName(projectId)).ConfigureAwait(false))
        {
            if (subscription.SubscriptionName.SubscriptionId.StartsWith(namePrefix, StringComparison.Ordinal))
            {
                deletions.Add(DeleteSubscription(subscriber, subscription.SubscriptionName));
            }
        }

        await Task.WhenAll(deletions).ConfigureAwait(false);
    }

    public static async Task DeleteTopicsWithPrefix(PublisherServiceApiClient publisher, string projectId, string namePrefix)
    {
        var deletions = new List<Task>();

        await foreach (var topic in publisher.ListTopicsAsync(new ProjectName(projectId)).ConfigureAwait(false))
        {
            if (topic.TopicName.TopicId.StartsWith(namePrefix, StringComparison.Ordinal))
            {
                deletions.Add(DeleteTopic(publisher, topic.TopicName));
            }
        }

        await Task.WhenAll(deletions).ConfigureAwait(false);
    }

    static async Task DeleteSubscription(SubscriberServiceApiClient subscriber, SubscriptionName name)
    {
        try
        {
            await subscriber.DeleteSubscriptionAsync(name).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            Console.WriteLine($"Unable to delete subscription '{name}': {exception}");
        }
    }

    static async Task DeleteTopic(PublisherServiceApiClient publisher, TopicName name)
    {
        try
        {
            await publisher.DeleteTopicAsync(name).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            Console.WriteLine($"Unable to delete topic '{name}': {exception}");
        }
    }
}
