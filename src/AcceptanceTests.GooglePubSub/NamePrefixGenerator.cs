using System;
using System.Text.RegularExpressions;
using NUnit.Framework;

// A Pub/Sub topic/subscription ID must start with a letter, so the prefix below starts with "at"
// instead of the raw base64. Test.ID is the same string for every call within one running test
// (it only changes between tests), so the endpoint side and the bridge side of the same test
// generate the same prefix without coordinating, letting one cleanup call cover both.
class NamePrefixGenerator
{
    static readonly string NamePrefix = $"at{Regex.Replace(Convert.ToBase64String(Guid.NewGuid().ToByteArray()), "[/+=]", "")}";

    public static string GetNamePrefix() => NamePrefix + TestContext.CurrentContext.Test.ID;
}
