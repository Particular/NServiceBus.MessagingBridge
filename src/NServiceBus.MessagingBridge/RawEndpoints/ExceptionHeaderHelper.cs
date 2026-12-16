namespace NServiceBus.Raw
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.Linq;
    using Microsoft.Extensions.Logging;

    using static BridgeHeaders;

    static class ExceptionHeaderHelper
    {
        const int MaxHeaderSize = 32 * 1024; // Half of 64KB to account for unicode + serializer overhead and 64 is AFAIK the lowest limit of all transports
        const int MaxHeaderLengthToPreventTooLargeHeaders = 16 * 1024;

        public static void SetExceptionHeaders(Dictionary<string, string> headers, Exception e, ILogger logger)
        {
            // Header values can be null, which the size calculation below tolerates.
            headers[ExceptionInfoExceptionType] = e.GetType().FullName!;

            if (e.InnerException != null)
            {
                headers[ExceptionInfoInnerExceptionType] = e.InnerException.GetType().FullName!;
            }

            headers[ExceptionInfoHelpLink] = e.HelpLink!;
            headers[ExceptionInfoMessage] = e.GetMessage();
            headers[ExceptionInfoSource] = e.Source!;
            headers[ExceptionInfoStackTrace] = e.ToString();
            headers[TimeOfFailure] = DateTimeOffsetHelper.ToWireFormattedString(DateTimeOffset.UtcNow);

            if (e.Data == null)
            {
                return;
            }

            foreach (DictionaryEntry entry in e.Data)
            {
                if (entry.Value == null)
                {
                    continue;
                }

                var value = entry.Value.ToString();
                var headerKey = ExceptionInfoDataPrefix + entry.Key;

                headers[headerKey] = value!;
            }

            var totalHeaderSize = headers.Sum(x => x.Key.Length + x.Value?.Length);

            TruncateHeaderAndWarnIfNeeded(headers, ExceptionInfoMessage, logger);
            TruncateHeaderAndWarnIfNeeded(headers, ExceptionInfoStackTrace, logger);

            if (logger.IsEnabled(LogLevel.Information))
            {
                foreach (var entry in headers)
                {
                    if (entry.Value == null)
                    {
                        continue;
                    }

                    if (entry.Value.Length > MaxHeaderLengthToPreventTooLargeHeaders)
                    {
                        logger.LogInformation("Header {HeaderKey} with value length {HeaderLength:N0} exceeds threshold of {MaxHeaderLength:N0} characters", entry.Key, entry.Value.Length, MaxHeaderLengthToPreventTooLargeHeaders);
                    }
                }
            }

            logger.LogDebug("Total size of header of keys and values is {TotalHeaderSize:N0} characters", totalHeaderSize);

            if (totalHeaderSize > MaxHeaderSize)
            {
                logger.LogWarning("Total size of header of keys and values is {TotalHeaderSize:N0} characters exceeds threshold of {MaxHeaderSize:N0} characters", totalHeaderSize, MaxHeaderSize);
            }
        }

        static void TruncateHeaderAndWarnIfNeeded(Dictionary<string, string> headers, string headerKeyName, ILogger logger)
        {
            var value = headers[headerKeyName];

            if (value.Length > MaxHeaderLengthToPreventTooLargeHeaders)
            {
                logger.LogWarning("Truncating header {HeaderKey} from {HeaderLength:N0} to {MaxHeaderLength:N0} characters. Original value:\n{HeaderValue}", headerKeyName, value.Length, MaxHeaderLengthToPreventTooLargeHeaders, value);
                value = value.Truncate(MaxHeaderLengthToPreventTooLargeHeaders);
                headers[headerKeyName] = value;
            }
        }

        static string GetMessage(this Exception exception)
        {
            try
            {
                return exception.Message;
            }
            catch (Exception)
            {
                return $"Could not read Message from exception type '{exception.GetType()}'.";
            }
        }

        static string Truncate(this string value, int maxLength) =>
            string.IsNullOrEmpty(value)
                ? value
                : (value.Length <= maxLength
                    ? value
                    : value.Substring(0, maxLength));
    }
}