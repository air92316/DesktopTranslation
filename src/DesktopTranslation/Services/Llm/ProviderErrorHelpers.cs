using System.ClientModel;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using DesktopTranslation.Models;

namespace DesktopTranslation.Services.Llm;

internal static class ProviderErrorHelpers
{
    public static ErrorKind Classify(Exception exception, CancellationToken ct)
    {
        if (exception is LlmRefusedException)
            return ErrorKind.Refused;

        switch (FindStatusCode(exception))
        {
            case 401: return ErrorKind.ApiKey;
            case 402: return ErrorKind.Quota;
            case 404: return ErrorKind.Model;
            case 408: return ErrorKind.Timeout;
            case 429: return ErrorKind.RateLimit;
            case >= 500: return ErrorKind.Busy;
        }

        if (exception is TaskCanceledException or TimeoutException && !ct.IsCancellationRequested)
            return ErrorKind.Timeout;

        if (exception is HttpRequestException || ContainsSocketException(exception))
            return ErrorKind.Network;

        return ErrorKind.Unknown;
    }

    public static bool ContainsSocketException(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is SocketException)
                return true;
        }

        return false;
    }

    public static bool HasStatusCode(Exception exception, HttpStatusCode expectedStatusCode) =>
        FindStatusCode(exception) == (int)expectedStatusCode;

    internal static int? FindStatusCode(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (GetStatusCodeValue(current) is { } status and not 0)
                return status;
        }

        return null;
    }

    private static int? GetStatusCodeValue(Exception exception)
    {
        if (exception is HttpRequestException httpException && httpException.StatusCode is { } httpStatusCode)
            return (int)httpStatusCode;

        if (exception is ClientResultException clientResultException)
            return clientResultException.Status;

        var property = exception.GetType().GetProperty("Status")
            ?? exception.GetType().GetProperty("StatusCode");

        if (property?.GetValue(exception) is HttpStatusCode enumStatusCode)
            return (int)enumStatusCode;

        if (property?.GetValue(exception) is int intStatusCode)
            return intStatusCode;

        return null;
    }
}
