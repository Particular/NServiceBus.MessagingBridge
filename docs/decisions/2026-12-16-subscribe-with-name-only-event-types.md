# Subscribe to events without emitting event types

Status: accepted on 2026-12-16.

Pull request: [#955](https://github.com/Particular/NServiceBus.MessagingBridge/pull/955).

## Context

The bridge subscribes to events on behalf of the endpoints it proxies. Endpoints register publishers with `BridgeEndpoint.RegisterPublisher`, which has three overloads: `RegisterPublisher<T>`, `RegisterPublisher(Type, string)`, and `RegisterPublisher(string, string)`. The [bridge documentation](https://docs.particular.net/nservicebus/bridge/configuration#registering-publishers) presents the string overload as a normal way to register a publisher. It shows a full name such as `Messages.OrderPlaced` for native pub/sub and an assembly-qualified name for message-driven pub/sub. A bridge therefore must work without a reference to the endpoints' message assemblies.

Native pub/sub goes through `ISubscriptionManager.SubscribeAll(MessageMetadata[], ...)` in NServiceBus core. `MessageMetadata` can only be constructed from a `Type`. `MessageMetadataRegistry.GetMessageMetadata(string)` also resolves to a `Type` or returns `null`. Core 10.3 has no way to subscribe by name.

To get a `Type` from a name, the bridge first tries `Type.GetType` and otherwise creates an empty type with Reflection.Emit (`RuntimeTypeGenerator`). Every registration goes through this path, including registrations made with a `Type`, because the overloads convert the type to a string immediately. The path also runs for message-driven transports, which only send the string.

Reflection.Emit is not available under NativeAOT. A NativeAOT build of the bridge that registers an event it cannot resolve fails at startup with `PlatformNotSupportedException: Dynamic code generation is not supported on this platform`. Under trimming with the JIT, the same registration works. Building the library with `IsAotCompatible=true` reports IL2057 twice (`Type.GetType` with a non-constant name) and IL3050 once (`AssemblyBuilder.DefineDynamicAssembly`).

The fix must not be a major breaking change. The three overloads in the public API must stay source and binary compatible.

### What transports read when subscribing

The decision depends on which members of the event `Type` the transports use on the subscribe path. The following was read from each transport at the version the bridge's acceptance tests reference:

| Transport | Members read on subscribe |
|---|---|
| Learning (NServiceBus 10.3.0-alpha.6) | `FullName` |
| NonDurable 1.2.0 | `FullName` |
| Azure Service Bus 6.6.2 | `FullName` |
| Amazon SQS 9.1.1 | `FullName`; custom mappings and caches keyed by `Type` |
| SQL Server 9.3.0 | `FullName` |
| Azure Storage Queues 14.1.0 | `FullName`; the storage account and subscription table are chosen from a map keyed by `Type` |
| Google Pub/Sub 1.0.0 | `FullName`, `IsInterface`, `IsAbstract`; explicit mappings keyed by `Type`; `DeclaringType` and `Name` in error messages |
| IBM MQ 1.0.1 | `FullName`, `Name`; routes keyed by `Type`; a descendant check that calls `eventType.IsAssignableFrom` for every type in the loaded assemblies |
| RabbitMQ 11.2.2, conventional topology | `Namespace`, `Name`, `BaseType`, `GetInterfaces()` |
| RabbitMQ 11.2.2, direct topology | `FullName`, `BaseType`, `GetInterfaces()` for the routing key |
| MSMQ | Nothing; it uses message-driven pub/sub with the string |

No transport reads `AssemblyQualifiedName`, `MessageMetadata.MessageHierarchy`, `MessageHierarchySerialized`, `TypeHandle`, `Module`, `GUID`, or the event's custom attributes on subscribe. SQL Server and Azure Storage Queues walk the type hierarchy only when they look up subscribers at publish time. The bridge creates `MessageMetadata` with the single-argument constructor, so the hierarchy it passes is empty in every case.

The current generator passes only the simple assembly name to `AssemblyBuilder`, because it splits the registered name at every comma. Emitted types therefore report version `0.0.0.0`, a neutral culture, and no public key token, whatever the registration says. The generator also caches type builders by full name, so two registrations with the same full name and different assemblies share one emitted type, which reports the first registration's assembly.

Before this decision, no acceptance test registered a publisher by string. Every test used a type that `Type.GetType` resolved, so the emitted-type path never ran against a real transport.

## Decision

The bridge no longer uses Reflection.Emit:

- A registration made with `RegisterPublisher<T>` or `RegisterPublisher(Type, string)` keeps the real `Type` and passes it to `SubscribeAll`. The internal subscription record stores the `Type` next to the string. The string is still used for configuration validation and for message-driven subscription messages.
- A registration made with `RegisterPublisher(string, string)` first tries `Type.GetType`. If the bridge has the message assembly, the transport gets the real type, exactly as it does today. Messages must not be lost, and string registrations that rely on the real type would otherwise stop receiving events. For example, a `Type`-keyed mapping in SQS, Azure Storage Queues, Google Pub/Sub, or IBM MQ would no longer apply, and the RabbitMQ direct topology would build a different routing key. The call carries an `UnconditionalSuppressMessage` for IL2057, because a `null` result is an expected outcome that the stand-in handles. NServiceBus core suppresses IL2057 for its own best-effort type loading on the same grounds (`MessageMetadataRegistry.Legacy.cs`). On .NET 10 default binding, a lookup resolves when the assembly is present with the same or a higher version, whatever public key token the registered name carries. It returns `null` when the assembly is missing or older than the requested version. It does not throw for these cases.
- When `Type.GetType` returns `null`, the registration uses a name-only stand-in type. The stand-in is a `TypeDelegator` subclass that reports the registered `FullName`, `Name`, `Namespace`, and `AssemblyQualifiedName`. Its `Assembly` is a name-only assembly that reproduces the current generator's identity: the simple assembly name only, version `0.0.0.0`, a neutral culture, no public key token, and `IsDynamic` set to `true`. The stand-in also reports `object` as its base type and has no interfaces, custom attributes, or custom attribute data. For a nested name such as `Ns.Outer+Inner`, its `DeclaringType` is a stand-in for `Ns.Outer`, so `IsNested` is `true` as it is for the emitted type. It splits the registered name at every comma and `+` like the current generator, and applies the naming rules of `TypeBuilder.DefineType`. It escapes `\`, `[`, `]`, `*`, and `&` in the full name and the name but not in the namespace. A leading dot belongs to the name, and so does one dot directly before the last one, so `Ns..Event` has the namespace `Ns` and the name `.Event`. Malformed and generic names therefore produce the same full names as before, and so the same topic and subscription names. It compares equal by full name. Its `TypeHandle` and `Module` throw `NotSupportedException`, because a `TypeDelegator` would otherwise return those of `System.Object` and silently merge every stand-in with `object` in handle-keyed caches. Two comparisons with the previous version, commit `a5e8a22`, verify this:

  - In process, 62 registration names and 6 registered types ran through the previous generator and the new code. Each comparison covered the type members that transports read and the names that the RabbitMQ, SQS, SQL Server, Azure Storage Queues, and IBM MQ transports derive with their own code. All names that transports derive were identical. The remaining differences were the previous generator's shared-cache effects, which a fresh previous generator does not show, and type registrations from a collectible load context, described under Consequences.
  - End to end, the previous and the new bridge subscribed with the same 20 registrations on the Learning transport and on RabbitMQ with the conventional and the direct topology. The subscription folders, exchanges, bindings, routing keys, and queues they created were identical.

  The stand-in output was identical under the JIT and NativeAOT.
- When the bridge falls back to the stand-in, it logs a warning at startup. The warning names the event and says that transport features that need the real type do not apply, and that the event should be registered with its type instead.
- `MessageMetadata` is created only for transports with native pub/sub. Message-driven transports use the string only.
- Both paths create `MessageMetadata` with the event type as its only hierarchy entry, `new MessageMetadata(type, [type])`. NServiceBus core always puts the message type first in the hierarchies it builds (`MessageMetadataRegistry.cs`), so this matches the shape a transport sees from an endpoint, while the previous empty hierarchy matched nothing core produces. The parent types are not included.
- `RegisterPublisher(string, string)` keeps its `Type.GetType` validation call, with the same IL2057 suppression and justification as the subscription lookup. Parsing with `System.Reflection.Metadata.TypeName` was considered, but it rejects `Foo, `, `,`, and `Foo[[`, which registration accepts today.

The public API does not change.

## Consequences

String and type registrations work under trimming and NativeAOT. The library builds with `IsAotCompatible=true` and without trimming or AOT warnings, with two IL2057 suppressions for the best-effort `Type.GetType` calls. The trimmed and NativeAOT sample tests register an event the bridge cannot load, verify that it is delivered, and fail on any IL2026, IL2057, or IL3050 warning attributed to the bridge sources. The public API approval file is unchanged, and package validation against version 5.1.1 passes.

The stand-in depends on transports reading only the members listed in the context section. If a transport starts to read other members on subscribe, such as `Assembly`, custom attributes, or `MessageHierarchy`, string subscriptions may break without a compile error. Mitigation: the shared acceptance test `Publishing_by_name_only` registers a publisher by a name the bridge cannot load and runs in every transport's suite, so a transport upgrade that breaks this assumption fails the suite.

The stand-in's assembly name, version, culture, public key token, `IsDynamic` value, and assembly-qualified name match the current generator's output. No transport reads the event type's assembly on subscribe, but a user-supplied naming convention, such as a custom RabbitMQ exchange name convention or SQS topic name generator, could read it. Strong naming does not affect the stand-in. A signed and an unsigned build of the stand-in differ only in their own assembly's token. Each registration gets its own stand-in, so two registrations with the same full name and different assemblies report their own assembly instead of the first one. They still compare equal, as the shared emitted type did. Accepted, because no transport reads the assembly.

`typeof(object).IsAssignableFrom(standIn)` returns `false`, while it returned `true` for the emitted type. The call runs on the runtime type, so the only way to change the result is to report `object` as the stand-in's `UnderlyingSystemType`. That makes `typeof(object).Equals((Type)standIn)` return `true` while `standIn.Equals(typeof(object))` returns `false`. Tests with `Dictionary`, `ConcurrentDictionary`, and `HashSet` kept both keys, because the hash codes differ, but correctness would then depend on the hash codes never colliding. RabbitMQ, SQS, Azure Storage Queues, Google Pub/Sub, and IBM MQ keep `Type`-keyed dictionaries. `typeof(object).IsAssignableFrom` is true for every class and gives a caller no information. Checks against marker or custom interfaces return `false` for both the emitted type and the stand-in. IBM MQ calls `IsAssignableFrom` on the event type itself, which runs the stand-in's own implementation. The stand-in returns `false` for every loaded type, as the emitted type did because nothing derives from it, so the check finds no descendants in both cases. Accepted, because symmetric equality matters more than this result.

Some string registrations still cannot receive events when the bridge does not have the real type. The bridge cannot see a transport's internal mappings, and it cannot recover a type hierarchy from a name. Three cases are known:

- A `Type`-keyed custom mapping in SQS, Google Pub/Sub, or IBM MQ does not apply. Google Pub/Sub and IBM MQ subscribe to the default topic instead of the mapped one. SQS subscribes to the event's default topic but not to the mapped topics, because its mappings add to the default subscription.
- An Azure Storage Queues account and table mapping does not apply, so the subscription is written to the default local subscription table. A publisher that reads another account's table does not see it.
- Under the RabbitMQ direct topology, an event with a non-marker base class or interface gets a routing key built from its full name alone. The publisher's routing key includes the hierarchy, so the binding does not match.

All three cases already exist with emitted types under the JIT, and none is covered by tests. Under trimming and NativeAOT, a message assembly that the bridge references can still be missing at runtime if the trimmer removed the type, which leads to the same fallback. Mitigation: the startup warning names every event that fell back to the stand-in and tells the user to register the event with its type. Unit tests and the trimmed and NativeAOT sample tests verify that the warning is logged. The bridge documentation on docs.particular.net needs the same guidance, which is follow-up work in the documentation repository.

Registrations made with a type behave as they did whenever `Type.GetType` resolved the name, which is the normal case because the type's assembly is loaded. `Type`-keyed custom transport mappings also apply to these registrations under NativeAOT. A type from a collectible or other non-default `AssemblyLoadContext` could not be found by its name, so the previous version subscribed with an emitted type for it. It now subscribes with the real type. The names transports derive are the same, but the transport also sees the type's real base type and interfaces.

A transport that starts to read `MessageHierarchy` on subscribe gets the event type but not its parents. This affects both paths equally. Mitigation: the per-transport review of subscribe-path members is repeated when transport versions are updated, and core is asked for a hierarchy builder, as described in the follow-up.

Follow-up: raise a request in NServiceBus core for a way to subscribe by message type name. Any such API also needs changes in every transport, because transports key mappings and caches by `Type`. The same request asks for a public, trimming-safe way to build the message hierarchy of a `Type` from a caller-supplied `isMessageType` function, so the bridge does not need its own copy of core's ordering.

## Alternative approaches

Mark the string overload with `[RequiresDynamicCode]` and `[RequiresUnreferencedCode]`. This changes an existing line in the public API approval file rather than adding one, and may be reported by ApiCompat as CP0016. Consumers that run trim analysis with warnings as errors would get new IL2026 and IL3050 errors. The annotation would also be wrong for message-driven transports and for names that resolve, where no dynamic code runs. Rejected.

Drop the `Type.GetType` lookup and always use the stand-in for string registrations. String registrations would behave the same in every build, and no warning suppression would be needed. A string registration that relies on a `Type`-keyed custom mapping or on the RabbitMQ direct topology hierarchy would stop receiving events even when the bridge has the message assembly. Rejected because it introduces message loss in deployments that work today.

Fail at startup instead of logging a warning when a string registration falls back to the stand-in. Most fallbacks are harmless, because most transports subscribe by full name. A startup failure would break the documented use of the string overload without a message assembly. Rejected.

Build the full message hierarchy on the type path, with core's ordering: interfaces ranked by how many interfaces they inherit, classes by base-type depth, descending. The ordering is short to reproduce. Which parents to keep depends on the endpoint's message conventions, which the bridge does not know. Core's marker-interface convention rejects the events of endpoints in unobtrusive mode, and `MessageMetadataRegistry.GetMessageMetadata` throws for them. A permissive filter keeps parents the endpoint drops, such as `IEquatable<T>` on records. Walking the interfaces of a caller-supplied `Type` also needs either `[DynamicallyAccessedMembers]` on the existing `RegisterPublisher` parameters, which changes existing lines in the public API approval file, or a warning suppression that accepts interfaces silently missing after trimming. Core shares one hierarchy builder between its own registration paths to keep their ordering consistent, which shows the drift risk of a second copy. No transport reads `MessageHierarchy` on subscribe, so no test could show whether the result is right. Rejected.

Keep Reflection.Emit when `RuntimeFeature.IsDynamicCodeSupported` is true and use the stand-in otherwise. This keeps the exact emitted-type behavior under the JIT. The acceptance suites run under the JIT, so they would never exercise the path NativeAOT uses. Rejected in favor of one path that the suites cover.

Parse registered names with `System.Reflection.Metadata.TypeName`, the type name parser built into .NET. It parses names correctly, and that is why it changes behavior: the previous version did not parse names but split them at every comma and let `TypeBuilder` apply its naming rules. For a generic name such as ``Foo`1[[Bar, Baz]], Asm``, `TypeName` reports ``Foo`1[[Bar, Baz]]`` where transports saw ``Foo`1\[\[Bar``. Array names and names with a leading dot also get different names, and a name without a namespace reports an empty namespace instead of `null`. Each difference changes topic, exchange, or subscription names, so an upgraded bridge would create new broker resources and leave the previous ones without consumers. `TypeName` also rejects names that registration accepts today, such as `Ns.Name*Ref, Asm`, `Foo, `, and `Foo[[`. For plain, versioned, signed, nested, and namespace-less names it gives the same results, so using it with a fallback for the rest would add a second code path without removing the first. The rules the stand-in reproduces belong to `TypeBuilder.DefineType`, which .NET does not expose outside Reflection.Emit. Rejected. Correct parsing, so that generic names match the publisher's topic, would be an intentional behavior change for a major version.

Generate stand-in types at compile time with a source generator and interceptors, modeled on core's `AddMessageType` and `AddHandler` interception. Interceptors only apply to call sites with constant arguments, so names read from configuration still need a runtime path. Generated types with the event's full name can conflict with the real types when the message assembly is referenced. Nested names need a generated containing type, and generic names need generated type arguments. The bridge package would also have to ship an analyzer and a new public entry point for the interceptor to call. Rejected.

Support only type registrations under NativeAOT. This contradicts the documented string overload and requires the bridge to reference every endpoint's message assemblies. It also removes the string overload for message-driven transports, which never needed a type. Rejected.

Add subscription by name to NServiceBus core. This is the point of most leverage, because it would remove the need for a `Type` on the subscribe path. It requires a core release and changes in every transport, and the bridge must keep supporting the transport versions in use today. Recorded as follow-up work, not as a prerequisite.

The first implementation of the bridge (commit `c98038e`, March 2022) passed the real `Type` when a registration had one and emitted a type otherwise. Commit `baedb29` removed the type path one day later. The commit and its pull request (#3) do not record why. This decision restores the type path because the string path cannot run under NativeAOT.
