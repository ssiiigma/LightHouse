using System.Reflection;

namespace Lighthouse.Mobile.Services.Api;

/// <summary>Адреса сервера, задана під час збірки (<c>-p:ApiBaseUrl=…</c>); без параметра — адреса хоста для емулятора Android.</summary>
internal static class ApiEndpoint
{
    public const string EmulatorDefault = "http://10.0.2.2:5080/";

    public static string Resolve()
    {
        var configured = typeof(ApiEndpoint).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "ApiBaseUrl")?.Value;

        var url = string.IsNullOrWhiteSpace(configured) ? EmulatorDefault : configured.Trim();
        return url.EndsWith('/') ? url : url + "/";
    }
}
