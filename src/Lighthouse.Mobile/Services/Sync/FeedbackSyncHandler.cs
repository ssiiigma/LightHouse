using System.Net;
using System.Text.Json;
using Lighthouse.Mobile.Data;
using Lighthouse.Mobile.Infrastructure;
using Lighthouse.Mobile.Services.Api;
using Lighthouse.Shared.Contracts.Recommendations;
using Lighthouse.Shared.Enums;

namespace Lighthouse.Mobile.Services.Sync;

/// <summary>Відгук, поставлений у чергу за завданням (порада без ключа сервера): ключ береться під час надсилання.</summary>
internal sealed record TaskFeedbackPayload(Guid TaskId, RecommendationAction Action);

/// <summary>Відгуки на рекомендації (приймаю/відхиляю) надсилаються з черги; ключ, якого сервер не знає, відкидається.</summary>
public sealed class FeedbackSyncHandler(IApiClient api) : IEntitySyncHandler
{
    public string EntityType => EntityTypes.Feedback;

    public int PullOrder => 40;

    public async Task PushAsync(OutboxItem item, CancellationToken ct)
    {
        try
        {
            using var document = JsonDocument.Parse(item.PayloadJson!);
            if (document.RootElement.TryGetProperty("taskId", out _))
            {
                var byTask = JsonSerializer.Deserialize<TaskFeedbackPayload>(item.PayloadJson!, AppJson.Options)!;
                await PushByTaskAsync(byTask, ct);
                return;
            }

            var request = JsonSerializer.Deserialize<FeedbackRequest>(item.PayloadJson!, AppJson.Options)!;
            await api.PostAsync<FeedbackRequest, FeedbackResponse>("api/recommendations/feedback", request, ct);
        }
        catch (ApiException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
        {
            // Ключ застарів (сервер зберігає неопрацьовані рекомендації 14 діб): відгук втратив сенс.
        }
    }

    private async Task PushByTaskAsync(TaskFeedbackPayload payload, CancellationToken ct)
    {
        var ranking = await api.GetAsync<RankingResponse>("api/recommendations/ranking", ct);
        var ranked = ranking.Ranked.FirstOrDefault(r => r.TaskId == payload.TaskId && r.RecommendationKey is not null);
        if (ranked is null)
        {
            return; // завдання вже не в трійці найкращих або його видалено
        }

        await api.PostAsync<FeedbackRequest, FeedbackResponse>(
            "api/recommendations/feedback", new FeedbackRequest(ranked.RecommendationKey!, payload.Action), ct);
    }

    public Task<int> PullAsync(CancellationToken ct) => Task.FromResult(0);

    public Task MarkFailedAsync(OutboxItem item) => Task.CompletedTask;
}