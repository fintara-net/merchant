using System.Net;

namespace PermissionApp.Infrastructure.PlusGateway;

/// <summary>Settings "PlusGateway". "Off" (the default) pauses loans; "Live" talks to the gateway.</summary>
public sealed class PlusGatewayOptions
{
    public const string Section = "PlusGateway";
    public const int MinSecretLength = 32;

    public string Mode { get; set; } = "Off";
    public string BaseUrl { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string HmacSecret { get; set; } = "";
    public int TimeoutSeconds { get; set; } = 10;

    public bool IsLive => Mode.Trim().Equals("Live", StringComparison.OrdinalIgnoreCase);

    /// <summary>What stops a Live setup from being used; empty when it can be. Names settings, never their values.</summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        var mode = Mode.Trim();
        if (!mode.Equals("Off", StringComparison.OrdinalIgnoreCase) && !IsLive)
        {
            problems.Add("PlusGateway:Mode must be \"Off\" or \"Live\".");
        }
        if (!IsLive)
        {
            return problems;
        }

        if (!Uri.TryCreate(BaseUrl.Trim(), UriKind.Absolute, out var url) || (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
        {
            problems.Add("PlusGateway:BaseUrl must be an absolute http(s) address.");
        }
        else if (url.Scheme == Uri.UriSchemeHttp && !IsLoopback(url))
        {
            problems.Add("PlusGateway:BaseUrl must use https (plain http is only allowed for localhost).");
        }
        if (string.IsNullOrWhiteSpace(ApiKey))
        {
            problems.Add("PlusGateway:ApiKey is missing.");
        }
        if (string.IsNullOrWhiteSpace(HmacSecret))
        {
            problems.Add("PlusGateway:HmacSecret is missing.");
        }
        else if (HmacSecret.Length < MinSecretLength)
        {
            problems.Add($"PlusGateway:HmacSecret is shorter than {MinSecretLength} characters.");
        }
        if (TimeoutSeconds is < 1 or > 60)
        {
            problems.Add("PlusGateway:TimeoutSeconds must be between 1 and 60.");
        }
        return problems;
    }

    private static bool IsLoopback(Uri url) =>
        url.IsLoopback || (IPAddress.TryParse(url.Host.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip));
}
