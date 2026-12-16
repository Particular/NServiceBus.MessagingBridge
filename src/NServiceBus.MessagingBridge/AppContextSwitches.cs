namespace NServiceBus;

using System;
using System.Diagnostics.CodeAnalysis;

static class AppContextSwitches
{
    public const string CustomCheckScanningSwitchName = "NServiceBus.MessagingBridge.EnableCustomCheckScanning";

    [FeatureSwitchDefinition(CustomCheckScanningSwitchName)]
    [FeatureGuard(typeof(RequiresUnreferencedCodeAttribute))]
#pragma warning disable IL4000 // NServiceBus.MessagingBridge.targets disables the switch for executables published with trimming or AOT.
    public static bool IsCustomCheckScanningEnabled =>
        !AppContext.TryGetSwitch(CustomCheckScanningSwitchName, out var isEnabled) || isEnabled;
#pragma warning restore IL4000
}
