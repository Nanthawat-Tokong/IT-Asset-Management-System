using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ItAsset.Api.Modules.Alerts;
using ItAsset.Api.Modules.Line;
using ItAsset.Api.Modules.Notifications;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ItAsset.Api.Tests.Line;

[Collection(ApiCollection.Name)]
public class LineTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Secret = "channel-secret-for-tests";
    private const string LineUser = "U0123456789abcdef0123456789abcdef";

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private WebApplicationFactory<Program> Enabled() => factory.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("Line:Enabled", "true");
        builder.UseSetting("Line:ChannelSecret", Secret);
        builder.UseSetting("Line:ChannelAccessToken", "token");
        builder.UseSetting("Line:AccountId", "@itasset");
    });

    private static RecordingLineMessenger LineOf(WebApplicationFactory<Program> host) => host.Services.GetRequiredService<RecordingLineMessenger>();

    private static string Sign(string body, string secret = Secret) =>
        Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body)));

    private static async Task<HttpResponseMessage> WebhookAsync(HttpClient client, string text, string from = LineUser, string? signature = null)
    {
        var body = JsonSerializer.Serialize(new
        {
            destination = "Uxxxx",
            events = new object[]
            {
                new
                {
                    type = "message",
                    source = new { type = "user", userId = from },
                    message = new { type = "text", id = "1", text },
                    replyToken = "r",
                    timestamp = 0,
                },
            },
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/line/webhook") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Add("X-Line-Signature", signature ?? Sign(body));
        return await client.SendAsync(request);
    }

    private static async Task<HttpClient> SignedInAsync(WebApplicationFactory<Program> host, User user)
    {
        var client = host.CreateClient();
        var login = await client.PostAsync("/api/v1/auth/login", JsonContent(new { username = user.Username, password = ApiFactory.DefaultPassword }));
        var token = (string)JsonNode.Parse(await login.Content.ReadAsStringAsync())!["accessToken"]!;
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static StringContent JsonContent(object value) => new(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");

    private static async Task<string> NewCodeAsync(HttpClient client)
    {
        var response = await client.PostAsync("/api/v1/me/line/link-code", null);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (string)JsonNode.Parse(await response.Content.ReadAsStringAsync())!["code"]!;
    }

    private static async Task<bool> LinkedAsync(HttpClient client) =>
        (bool)JsonNode.Parse(await client.GetStringAsync("/api/v1/me/line"))!["linked"]!;

    [Fact]
    public async Task With_line_off_the_status_says_so_and_the_webhook_is_not_there()
    {
        var client = await factory.CreateClientAsAsync(UserRole.User);

        var status = JsonNode.Parse(await client.GetStringAsync("/api/v1/me/line"))!;
        ((bool)status["enabled"]!).Should().BeFalse();
        (await client.PostAsync("/api/v1/me/line/link-code", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await WebhookAsync(factory.CreateClient(), "ABCD-EFGH")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Sending_the_code_to_the_official_account_links_the_line_account()
    {
        var user = await factory.CreateUserAsync(UserRole.User);
        await using var host = Enabled();
        var client = await SignedInAsync(host, user);
        var code = await NewCodeAsync(client);
        code.Should().MatchRegex("^[A-Z2-9]{4}-[A-Z2-9]{4}$");

        // People type it as they like: lower case, without the dash, with spaces.
        (await WebhookAsync(host.CreateClient(), $"  {code.Replace("-", " ").ToLowerInvariant()} ")).StatusCode.Should().Be(HttpStatusCode.OK);

        (await LinkedAsync(client)).Should().BeTrue();
        (await factory.FindUserAsync(user.Id)).LineUserId.Should().Be(LineUser);
        LineOf(host).Sent.Should().ContainSingle(m => m.To == LineUser);
        // Used once only.
        (await WebhookAsync(host.CreateClient(), code, from: "U99999999999999999999999999999999")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.FindUserAsync(user.Id)).LineUserId.Should().Be(LineUser);
    }

    [Fact]
    public async Task A_request_without_the_right_signature_changes_nothing()
    {
        var user = await factory.CreateUserAsync(UserRole.User);
        await using var host = Enabled();
        var code = await NewCodeAsync(await SignedInAsync(host, user));

        var forged = await WebhookAsync(host.CreateClient(), code, signature: Sign("something else"));

        forged.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await factory.FindUserAsync(user.Id)).LineUserId.Should().BeNull();
    }

    [Fact]
    public async Task A_code_expires_after_ten_minutes()
    {
        var user = await factory.CreateUserAsync(UserRole.User);
        await using var host = Enabled();
        var code = await NewCodeAsync(await SignedInAsync(host, user));
        factory.Clock.Now = factory.Clock.Now.AddMinutes(11);

        await WebhookAsync(host.CreateClient(), code);

        (await factory.FindUserAsync(user.Id)).LineUserId.Should().BeNull();
    }

    [Fact]
    public async Task One_line_account_belongs_to_one_user_at_a_time_and_can_be_unlinked()
    {
        var first = await factory.CreateUserAsync(UserRole.User);
        var second = await factory.CreateUserAsync(UserRole.User);
        await using var host = Enabled();
        var firstClient = await SignedInAsync(host, first);
        var secondClient = await SignedInAsync(host, second);
        await WebhookAsync(host.CreateClient(), await NewCodeAsync(firstClient));

        await WebhookAsync(host.CreateClient(), await NewCodeAsync(secondClient));

        (await LinkedAsync(firstClient)).Should().BeFalse();
        (await LinkedAsync(secondClient)).Should().BeTrue();
        (await secondClient.DeleteAsync("/api/v1/me/line")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await LinkedAsync(secondClient)).Should().BeFalse();
    }

    private static async Task AddPendingAsync(ApiFactory factory, User user, string? email, string? lineUserId)
    {
        await factory.ExecuteAsync(async db =>
        {
            await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s
                .SetProperty(u => u.Email, email).SetProperty(u => u.LineUserId, lineUserId));
            db.Notifications.Add(new Notification { UserId = user.Id, Type = NotificationType.WarrantyExpiring, Message = "ประกันใกล้หมด", EmailPending = true });
            await db.SaveChangesAsync();
        });
    }

    private static async Task<int> SendDigestAsync(WebApplicationFactory<Program> host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DigestService>().SendPendingAsync(CancellationToken.None);
    }

    [Fact]
    public async Task The_daily_digest_also_goes_to_a_linked_line_account()
    {
        var user = await factory.CreateUserAsync(UserRole.Staff);
        await AddPendingAsync(factory, user, "a@example.test", LineUser);
        await using var host = Enabled();

        await SendDigestAsync(host);

        host.Services.GetRequiredService<RecordingEmailSender>().Sent.Should().ContainSingle();
        LineOf(host).Sent.Should().ContainSingle(m => m.To == LineUser && m.Text.Contains("ประกันใกล้หมด"));
    }

    [Fact]
    public async Task A_line_failure_never_holds_back_the_email()
    {
        var user = await factory.CreateUserAsync(UserRole.Staff);
        await AddPendingAsync(factory, user, "a@example.test", LineUser);
        await using var host = Enabled();
        LineOf(host).Fail = true;

        await SendDigestAsync(host);

        host.Services.GetRequiredService<RecordingEmailSender>().Sent.Should().ContainSingle();
        (await factory.QueryAsync(db => db.Notifications.Count(n => n.EmailPending))).Should().Be(0);
    }

    [Fact]
    public async Task Someone_with_line_but_no_email_still_gets_the_digest()
    {
        var user = await factory.CreateUserAsync(UserRole.Staff);
        await AddPendingAsync(factory, user, null, LineUser);
        await using var host = Enabled();

        (await SendDigestAsync(host)).Should().Be(1);

        LineOf(host).Sent.Should().ContainSingle();
        (await factory.QueryAsync(db => db.Notifications.Count(n => n.EmailPending))).Should().Be(0);
    }

    [Fact]
    public async Task The_messenger_pushes_a_text_message_with_the_channel_token()
    {
        var handler = new CapturingHandler();
        var messenger = new LineMessenger(new HttpClient(handler) { BaseAddress = new Uri("https://api.line.test") },
            Options.Create(new LineOptions { ChannelAccessToken = "tok" }), NullLogger<LineMessenger>.Instance);

        await messenger.PushAsync(LineUser, new string('ก', 6000), CancellationToken.None);

        handler.Request!.RequestUri!.AbsolutePath.Should().Be("/v2/bot/message/push");
        handler.Request.Headers.Authorization!.ToString().Should().Be("Bearer tok");
        var body = JsonNode.Parse(handler.Body!)!;
        ((string)body["to"]!).Should().Be(LineUser);
        ((string)body["messages"]![0]!["type"]!).Should().Be("text");
        ((string)body["messages"]![0]!["text"]!).Length.Should().BeLessThanOrEqualTo(LineMessenger.MaxTextLength);
    }

    [Fact]
    public async Task A_rejected_push_is_reported_as_a_delivery_failure()
    {
        var messenger = new LineMessenger(new HttpClient(new CapturingHandler(HttpStatusCode.Unauthorized)) { BaseAddress = new Uri("https://api.line.test") },
            Options.Create(new LineOptions { ChannelAccessToken = "bad" }), NullLogger<LineMessenger>.Instance);

        var act = () => messenger.PushAsync(LineUser, "x", CancellationToken.None);

        await act.Should().ThrowAsync<LineDeliveryException>();
    }

    private sealed class CapturingHandler(HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent("{}") };
        }
    }
}
