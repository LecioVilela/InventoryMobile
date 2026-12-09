using System.Net;
using System.Security.Authentication;
using Flurl.Http;

namespace InventoryMobile.Repositories;

internal enum AuthenticationFailure
{
    Unauthorized,
    Forbidden,
    ServerUnavailable,
    Timeout,
    Network,
    Tls,
    UnexpectedResponse,
    SessionUnavailable
}

internal sealed class AuthenticationRequestException(AuthenticationFailure failure) : Exception(failure.ToString())
{
    public AuthenticationFailure Failure { get; } = failure;

    public static AuthenticationRequestException FromHttp(FlurlHttpException exception, CancellationToken cancellationToken)
    {
        if (exception.StatusCode is null)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        var failure = exception.StatusCode switch
        {
            (int)HttpStatusCode.Unauthorized => AuthenticationFailure.Unauthorized,
            (int)HttpStatusCode.Forbidden => AuthenticationFailure.Forbidden,
            (int)HttpStatusCode.RequestTimeout => AuthenticationFailure.Timeout,
            >= 500 and < 600 => AuthenticationFailure.ServerUnavailable,
            null => ClassifyTransportFailure(exception),
            _ => AuthenticationFailure.UnexpectedResponse
        };
        return new AuthenticationRequestException(failure);
    }

    private static AuthenticationFailure ClassifyTransportFailure(FlurlHttpException exception)
    {
        if (exception is FlurlHttpTimeoutException)
        {
            return AuthenticationFailure.Timeout;
        }

        for (var cause = exception.InnerException; cause is not null; cause = cause.InnerException)
        {
            if (cause is AuthenticationException or HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError })
            {
                return AuthenticationFailure.Tls;
            }

#if IOS || MACCATALYST
            if (cause is Foundation.NSErrorException native
                && (native.Error.Domain == Foundation.NSError.NSUrlErrorDomain
                    || native.Error.Domain == Foundation.NSError.CFNetworkErrorDomain))
            {
                switch ((Foundation.NSUrlError)(long)native.Error.Code)
                {
                    case Foundation.NSUrlError.TimedOut:
                        return AuthenticationFailure.Timeout;
                    case Foundation.NSUrlError.SecureConnectionFailed:
                    case Foundation.NSUrlError.ServerCertificateHasBadDate:
                    case Foundation.NSUrlError.ServerCertificateUntrusted:
                    case Foundation.NSUrlError.ServerCertificateHasUnknownRoot:
                    case Foundation.NSUrlError.ServerCertificateNotYetValid:
                    case Foundation.NSUrlError.ClientCertificateRejected:
                    case Foundation.NSUrlError.ClientCertificateRequired:
                        return AuthenticationFailure.Tls;
                }
            }
#endif
        }

        return AuthenticationFailure.Network;
    }
}
