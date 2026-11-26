namespace PortalBoxImager.Tests.Fakes;

/// <summary>
/// Passes requests on to <paramref name="inner"/>, but holds back each one whose path starts with
/// <see cref="HoldPrefix"/> until <see cref="Release"/> is called: a slow answer that arrives late.
/// Held requests ignore cancellation, as a reply already on its way would.
/// </summary>
public sealed class GatedHttpHandler(HttpMessageHandler inner) : HttpMessageHandler
{
    private readonly HttpMessageInvoker next = new(inner, disposeHandler: false);
    private readonly TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public string? HoldPrefix { get; set; }

    public void Release() => gate.TrySetResult();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (HoldPrefix is { } prefix && request.RequestUri!.AbsolutePath.StartsWith(prefix, StringComparison.Ordinal))
        {
            await gate.Task;
            return await next.SendAsync(request, CancellationToken.None);
        }

        return await next.SendAsync(request, ct);
    }
}
