using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lighthouse.Shared.Contracts.Recommendations;
using Lighthouse.Shared.Contracts.Tasks;
using Lighthouse.Shared.Enums;

namespace Lighthouse.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class RecommendationsApiTests(ApiFixture fixture)
{
    private sealed record RankedItem(Guid TaskId, string? Key, string[] ReasonCodes);

    private static async Task<Guid> PutAsync(HttpClient client, string title, TaskPriority priority, DateTime? deadline)
    {
        var id = Guid.NewGuid();
        var response = await client.PutAsJsonAsync($"/api/tasks/{id}",
            new UpsertTaskRequest(title, null, deadline, priority, null, null, null, null, [], DateTime.UtcNow));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return id;
    }

    private static async Task<List<RankedItem>> RankingAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/recommendations/ranking");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = await response.Content.ReadFromJsonAsync<JsonElement>();

        return root.GetProperty("ranked").EnumerateArray().Select(item => new RankedItem(
            item.GetProperty("taskId").GetGuid(),
            item.TryGetProperty("recommendationKey", out var key) && key.ValueKind == JsonValueKind.String ? key.GetString() : null,
            item.TryGetProperty("reasons", out var reasons)
                ? reasons.EnumerateArray().Select(r => r.GetProperty("code").GetString()!).ToArray()
                : [])).ToList();
    }

    /// <summary>Відповідь про відгук: першe логічне значення (не залежить від назви властивості).</summary>
    private static async Task<(HttpStatusCode Status, bool Applied)> FeedbackAsync(HttpClient client, string key, RecommendationAction action)
    {
        var response = await client.PostAsJsonAsync("/api/recommendations/feedback", new FeedbackRequest(key, action));
        if (response.StatusCode != HttpStatusCode.OK)
        {
            return (response.StatusCode, false);
        }

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var applied = body.EnumerateObject()
            .Where(p => p.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            .Select(p => p.Value.GetBoolean())
            .FirstOrDefault();
        return (response.StatusCode, applied);
    }

    [SqlServerFact]
    public async Task Ranking_PutsOverdueAndImminentCriticalFirst_ThenByPriority()
    {
        var user = await fixture.Factory.RegisterAsync();
        var overdue = await PutAsync(user.Client, "Overdue", TaskPriority.Low, DateTime.UtcNow.AddHours(-1));
        var critical = await PutAsync(user.Client, "Critical soon", TaskPriority.Critical, DateTime.UtcNow.AddHours(10));
        var medium = await PutAsync(user.Client, "Medium", TaskPriority.Medium, null);
        var low = await PutAsync(user.Client, "Low", TaskPriority.Low, null);

        var ranked = await RankingAsync(user.Client);

        Assert.Equal(4, ranked.Count);
        Assert.Equal(new[] { overdue, critical }.OrderBy(i => i), ranked.Take(2).Select(r => r.TaskId).OrderBy(i => i));
        Assert.True(ranked.FindIndex(r => r.TaskId == medium) < ranked.FindIndex(r => r.TaskId == low));
        Assert.Contains("overdue", ranked.Single(r => r.TaskId == overdue).ReasonCodes);
    }

    [SqlServerFact]
    public async Task Ranking_ForAnEmptyAccount_IsEmpty_AndTheTopThreeGetDistinctKeys()
    {
        var user = await fixture.Factory.RegisterAsync();
        Assert.Empty(await RankingAsync(user.Client));

        for (var i = 0; i < 5; i++)
        {
            await PutAsync(user.Client, $"Task {i}", TaskPriority.Medium, DateTime.UtcNow.AddDays(i + 1));
        }

        var keys = (await RankingAsync(user.Client)).Take(3).Select(r => r.Key).ToList();

        Assert.All(keys, key => Assert.False(string.IsNullOrEmpty(key)));
        Assert.Equal(3, keys.Distinct().Count());
    }

    [SqlServerFact]
    public async Task Feedback_IsAppliedOnce_ForAcceptedAndRejected()
    {
        var user = await fixture.Factory.RegisterAsync();
        await PutAsync(user.Client, "One", TaskPriority.High, DateTime.UtcNow.AddDays(1));
        await PutAsync(user.Client, "Two", TaskPriority.Medium, DateTime.UtcNow.AddDays(2));
        var keys = (await RankingAsync(user.Client)).Take(2).Select(r => r.Key!).ToList();

        var accepted = await FeedbackAsync(user.Client, keys[0], RecommendationAction.Accepted);
        var repeated = await FeedbackAsync(user.Client, keys[0], RecommendationAction.Accepted); // ідемпотентність
        var rejected = await FeedbackAsync(user.Client, keys[1], RecommendationAction.Rejected);

        Assert.Equal(HttpStatusCode.OK, accepted.Status);
        Assert.True(accepted.Applied);
        Assert.False(repeated.Status == HttpStatusCode.OK && repeated.Applied);
        Assert.True(rejected.Applied);
    }

    [SqlServerFact]
    public async Task Feedback_WithUnknownOrForeignKey_IsNotApplied()
    {
        var owner = await fixture.Factory.RegisterAsync();
        var intruder = await fixture.Factory.RegisterAsync();
        await PutAsync(owner.Client, "Mine", TaskPriority.High, DateTime.UtcNow.AddDays(1));
        var key = (await RankingAsync(owner.Client))[0].Key!;

        var unknown = await FeedbackAsync(owner.Client, Guid.NewGuid().ToString(), RecommendationAction.Accepted);
        var foreign = await FeedbackAsync(intruder.Client, key, RecommendationAction.Accepted);

        Assert.False(unknown.Status == HttpStatusCode.OK && unknown.Applied);
        Assert.False(foreign.Status == HttpStatusCode.OK && foreign.Applied);

        // Ключ власника після спроби чужого користувача все ще чинний.
        Assert.True((await FeedbackAsync(owner.Client, key, RecommendationAction.Accepted)).Applied);
    }

    [SqlServerFact]
    public async Task Recommendations_RequireAuthentication()
    {
        var anonymous = fixture.Factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/recommendations/ranking")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(
            "/api/recommendations/feedback", new FeedbackRequest("x", RecommendationAction.Accepted))).StatusCode);
    }
}