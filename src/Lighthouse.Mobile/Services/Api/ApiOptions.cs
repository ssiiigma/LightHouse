namespace Lighthouse.Mobile.Services.Api;

/// <summary>
/// Базова адреса API. Задається під час збірки параметром <c>-p:ApiBaseUrl=…</c> (див. <see cref="ApiEndpoint"/>);
/// без параметра емулятор Android звертається до комп'ютера через 10.0.2.2.
/// </summary>
public static class ApiOptions
{
    public static readonly string BaseUrl = ApiEndpoint.Resolve();
}
