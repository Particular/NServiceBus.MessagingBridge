using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using NServiceBus;
using NUnit.Framework;

public class BridgeEndpointConfigurationTests
{
    [Test]
    public void Should_allow_subscribing_by_type()
    {
        var endpoint = new BridgeEndpoint("Sales");

        endpoint.RegisterPublisher<MyEvent>("Billing");
        endpoint.RegisterPublisher(typeof(MyOtherEvent), "Shipping");

        var billingSubscription = endpoint.Subscriptions.SingleOrDefault(t => t.EventTypeAssemblyQualifiedName == typeof(MyEvent).AssemblyQualifiedName);
        Assert.That(billingSubscription.Publisher, Is.EqualTo("Billing"));

        var shippingSubscription = endpoint.Subscriptions.SingleOrDefault(t => t.EventTypeAssemblyQualifiedName == typeof(MyOtherEvent).AssemblyQualifiedName);
        Assert.That(shippingSubscription.Publisher, Is.EqualTo("Shipping"));

    }

    [Test]
    public void Should_keep_the_type_of_type_registrations_only()
    {
        var endpoint = new BridgeEndpoint("Sales");

        endpoint.RegisterPublisher<MyEvent>("Billing");
        endpoint.RegisterPublisher(typeof(MyOtherEvent), "Shipping");
        endpoint.RegisterPublisher(typeof(MyEvent).AssemblyQualifiedName, "Billing");

        Assert.That(endpoint.Subscriptions.Select(s => s.EventType), Is.EqualTo(new[] { typeof(MyEvent), typeof(MyOtherEvent), null }));
    }

    [Test]
    public void Should_drop_the_neutral_culture_and_null_token_from_the_name_of_unsigned_types()
    {
        var unsignedType = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Unsigned.Contracts"), AssemblyBuilderAccess.RunAndCollect)
            .DefineDynamicModule("Unsigned.Contracts")
            .DefineType("Contracts.UnsignedEvent", TypeAttributes.Public)
            .CreateType();
        var endpoint = new BridgeEndpoint("Sales");

        endpoint.RegisterPublisher(unsignedType, "Billing");

        var subscription = endpoint.Subscriptions.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(subscription.EventTypeAssemblyQualifiedName, Is.EqualTo("Contracts.UnsignedEvent, Unsigned.Contracts, Version=0.0.0.0"));
            Assert.That(subscription.EventType, Is.SameAs(unsignedType));
        }
    }

    [Test]
    public void Should_reject_missing_arguments()
    {
        var endpoint = new BridgeEndpoint("Sales");
        var genericParameter = typeof(System.Collections.Generic.List<>).GetGenericArguments()[0];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => endpoint.RegisterPublisher((string)null, "Billing"), Throws.TypeOf<ArgumentNullException>().With.Property("ParamName").EqualTo("eventTypeAssemblyQualifiedName"));
            Assert.That(() => endpoint.RegisterPublisher(" ", "Billing"), Throws.TypeOf<ArgumentException>().With.Property("ParamName").EqualTo("eventTypeAssemblyQualifiedName"));
            Assert.That(() => endpoint.RegisterPublisher("Messages.OrderPlaced", " "), Throws.TypeOf<ArgumentException>().With.Property("ParamName").EqualTo("publisher"));
            Assert.That(() => endpoint.RegisterPublisher((Type)null, "Billing"), Throws.TypeOf<ArgumentNullException>().With.Property("ParamName").EqualTo("eventType"));
            Assert.That(() => endpoint.RegisterPublisher(typeof(MyEvent), " "), Throws.TypeOf<ArgumentException>().With.Property("ParamName").EqualTo("publisher"));
            Assert.That(() => endpoint.RegisterPublisher<MyEvent>(" "), Throws.TypeOf<ArgumentException>().With.Property("ParamName").EqualTo("publisher"));
            Assert.That(() => endpoint.RegisterPublisher(genericParameter, "Billing"), Throws.TypeOf<ArgumentNullException>().With.Property("ParamName").EqualTo("eventTypeAssemblyQualifiedName"));
            Assert.That(endpoint.Subscriptions, Is.Empty);
        }
    }

    [Test]
    public void Should_reject_names_with_an_invalid_assembly_name()
    {
        var endpoint = new BridgeEndpoint("Sales");

        Assert.That(() => endpoint.RegisterPublisher("Messages.OrderPlaced, Contracts, Version=abc", "Billing"),
            Throws.ArgumentException.With.Message.StartsWith("The event type assembly qualified name is invalid"));
        Assert.That(endpoint.Subscriptions, Is.Empty);
    }

    [TestCase("Messages.OrderPlaced")]
    [TestCase("Foo, ")]
    [TestCase("Foo[[")]
    [TestCase("Foo`1[[Bar, Baz]], Asm")]
    [TestCase(@"Ns.Weird*Name&Ref\Back, Asm")]
    public void Should_accept_names_the_bridge_accepted_before(string name)
    {
        var endpoint = new BridgeEndpoint("Sales");

        endpoint.RegisterPublisher(name, "Billing");

        Assert.That(endpoint.Subscriptions.Single().EventTypeAssemblyQualifiedName, Is.EqualTo(name));
    }

    class MyEvent
    {
    }

    class MyOtherEvent
    {
    }
}

