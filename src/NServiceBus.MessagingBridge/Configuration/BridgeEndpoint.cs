namespace NServiceBus
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics.CodeAnalysis;

    /// <summary>
    /// Configuration options for a specific endpoint in the bridge
    /// </summary>
    public class BridgeEndpoint
    {
        /// <summary>
        /// Initializes an endpoint in the bridge with the given name
        /// </summary>
        public BridgeEndpoint(string name)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);

            Name = name;
        }

        /// <summary>
        /// Initializes an endpoint in the bridge with the given name and a specific transport address.
        /// This overload is needed when using an MSMQ endpoint and the bridge is running on a separate server.
        /// </summary>
        public BridgeEndpoint(string name, string queueAddress)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentException.ThrowIfNullOrWhiteSpace(queueAddress);

            Name = name;
            QueueAddress = queueAddress;
        }

        /// <summary>
        /// Registers the publisher of the event type `T`
        /// </summary>
        public void RegisterPublisher<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.Interfaces)] T>(string publisher)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(publisher);

            RegisterPublisher(typeof(T), publisher);
        }

        /// <summary>
        /// Registers the publisher of the given event type
        /// </summary>
        public void RegisterPublisher([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.Interfaces)] Type eventType, string publisher)
        {
            ArgumentNullException.ThrowIfNull(eventType);
            ArgumentException.ThrowIfNullOrWhiteSpace(publisher);

            var fullyQualifiedAssemblyTypeName = eventType.AssemblyQualifiedName;

            const string NeutralSuffix = ", Culture=neutral, PublicKeyToken=null";

            if (fullyQualifiedAssemblyTypeName?.EndsWith(NeutralSuffix) == true)
            {
                fullyQualifiedAssemblyTypeName = fullyQualifiedAssemblyTypeName.Substring(0, fullyQualifiedAssemblyTypeName.Length - NeutralSuffix.Length);
            }

            // Rejects the null name of a generic type parameter with an ArgumentNullException.
            AddSubscription(fullyQualifiedAssemblyTypeName!, eventType, publisher);
        }

        /// <summary>
        /// Registers the publisher of the given event type using its assembly fully-qualified name i.e `MyNamespace.EventName, AssemblyName, Version=1.0.0.0` (the culture and public keys are ignored by NServiceBus)
        /// </summary>
        public void RegisterPublisher(string eventTypeAssemblyQualifiedName, string publisher) =>
            AddSubscription(eventTypeAssemblyQualifiedName, null, publisher);

        [UnconditionalSuppressMessage("Trimming", "IL2057", Justification = "The lookup only validates the name. Its result is ignored, so a type that trimming removed is still a valid registration.")]
        void AddSubscription(string eventTypeAssemblyQualifiedName, Type? eventType, string publisher)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(eventTypeAssemblyQualifiedName);
            ArgumentException.ThrowIfNullOrWhiteSpace(publisher);

            try
            {
                // Try retrieving type, this will validate the assembly qualified name. A value cannot
                // be parsed it will throw. If it can be parsed it doesn't mean the type can be
                // resolved thus the result is ignored.
                _ = Type.GetType(eventTypeAssemblyQualifiedName, false);
                Subscriptions.Add(new Subscription(eventTypeAssemblyQualifiedName, eventType, publisher));
            }
            catch
            {
                throw new ArgumentException("The event type assembly qualified name is invalid", eventTypeAssemblyQualifiedName);
            }
        }

        internal string Name { get; private set; }

        internal string? QueueAddress { get; private set; }

        internal IList<Subscription> Subscriptions { get; } = [];

        internal class Subscription
        {
            public Subscription(string eventTypeAssemblyQualifiedName, Type? eventType, string publisher)
            {
                EventTypeAssemblyQualifiedName = eventTypeAssemblyQualifiedName;
                EventType = eventType;
                Publisher = publisher;
            }

            public string EventTypeAssemblyQualifiedName { get; private set; }

            public Type? EventType { get; private set; }

            public string Publisher { get; private set; }
        }
    }
}