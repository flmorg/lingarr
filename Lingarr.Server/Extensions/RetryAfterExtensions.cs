namespace Lingarr.Server.Extensions;

public static class RetryAfterExtensions
{
    private const string RetryAfterDataKey = "RetryAfter";
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(5);

    public static TException WithRetryAfter<TException>(this TException exception, HttpResponseMessage response)
        where TException : Exception
    {
        TimeSpan? retryAfter = GetRetryAfter(response);
        if (retryAfter.HasValue)
        {
            exception.Data[RetryAfterDataKey] = retryAfter.Value;
        }

        return exception;
    }

    public static TimeSpan GetRetryDelay(this Exception exception, TimeSpan backoff)
    {
        TimeSpan? retryAfter = exception.Data[RetryAfterDataKey] as TimeSpan?;
        return CapDelay(retryAfter, backoff);
    }

    public static TimeSpan GetRetryDelay(this HttpResponseMessage response, TimeSpan backoff)
    {
        return CapDelay(GetRetryAfter(response), backoff);
    }

    private static TimeSpan CapDelay(TimeSpan? retryAfter, TimeSpan backoff)
    {
        TimeSpan delay = retryAfter.HasValue && retryAfter.Value > backoff ? retryAfter.Value : backoff;
        return delay > MaxRetryDelay ? MaxRetryDelay : delay;
    }

    private static TimeSpan? GetRetryAfter(HttpResponseMessage response)
    {
        System.Net.Http.Headers.RetryConditionHeaderValue? header = response.Headers.RetryAfter;
        if (header?.Delta != null)
        {
            return header.Delta.Value;
        }

        if (header?.Date != null)
        {
            TimeSpan untilDate = header.Date.Value - DateTimeOffset.UtcNow;
            return untilDate > TimeSpan.Zero ? untilDate : TimeSpan.Zero;
        }

        return null;
    }
}
