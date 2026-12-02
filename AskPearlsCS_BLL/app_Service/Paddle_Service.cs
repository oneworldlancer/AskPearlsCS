using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using AskPearlsCS_DAL.app_Repository;

using AskPearlsCS_DOMAIN.app_ContractsManager;

using Microsoft.Extensions.Options;
namespace AskPearlsCS_BLL.app_Service;

public sealed class Paddle_Service(IPaddle_Repository repository, HttpClient client, IOptions<PaddleOptions> options)
{
    private PaddleOptions Settings => options.Value;
    public async Task<PaddleCheckoutResult> CheckoutAsync(string owner, PaddleCheckoutRequest request, CancellationToken ct)
    {
        if (!Settings.Enabled || Settings.Environment != "Sandbox" || string.IsNullOrWhiteSpace(Settings.ApiKey) || string.IsNullOrWhiteSpace(Settings.ClientSideToken)) throw new InvalidOperationException("Sandbox checkout disabled.");
        if (string.IsNullOrWhiteSpace(request.PlanCode) || request.PlanCode.Length > 64 || request.BillingInterval is not ("month" or "year")) throw new ArgumentException("Invalid plan.");
        var price = await repository.PriceAsync(Settings.Environment, request.PlanCode, request.BillingInterval, ct);
        if (price is null || !price.StartsWith("pri_")) throw new ArgumentException("Plan unavailable.");
        var id = Guid.NewGuid(); await repository.ReserveAsync(id, Settings.Environment, owner, price, ct);
        using var message = new HttpRequestMessage(HttpMethod.Post, "https://sandbox-api.paddle.com/transactions");
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Settings.ApiKey);
        message.Content = JsonContent.Create(new { items = new[] { new { price_id = price, quantity = 1 } }, collection_mode = "automatic", custom_data = new { askpearls_checkout_id = id.ToString("D") } });
        using var response = await client.SendAsync(message, ct); response.EnsureSuccessStatusCode();
        using var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var txn = result.RootElement.GetProperty("data").GetProperty("id").GetString() ?? throw new InvalidOperationException("Missing transaction.");
        await repository.AttachAsync(id, txn, ct);
        return new(txn, Settings.ClientSideToken, Settings.Environment);
    }

    public bool Verify(byte[] body, string header)
    {
        Console.WriteLine("");
        Console.WriteLine("========================================");
        Console.WriteLine("PADDLE WEBHOOK VERIFICATION STARTED");
        Console.WriteLine("========================================");

        // 1. Environment validation
        Console.WriteLine($"Environment: {Settings.Environment}");

        if (Settings.Environment != "Sandbox")
        {
            Console.WriteLine("FAILED: Invalid environment.");
            return false;
        }

        // 2. Secret validation
        if (string.IsNullOrWhiteSpace(Settings.WebhookSecret))
        {
            Console.WriteLine("FAILED: Webhook secret is empty.");
            return false;
        }

        Console.WriteLine(
            $"Secret length: {Settings.WebhookSecret.Length}");

        Console.WriteLine(
            $"Matches V2 secret suffix: " +
            $"{Settings.WebhookSecret.EndsWith("vrRu", StringComparison.Ordinal)}");

        // 3. Request validation
        Console.WriteLine($"Body length: {body.Length}");
        Console.WriteLine($"Header exists: {!string.IsNullOrWhiteSpace(header)}");

        if (string.IsNullOrWhiteSpace(header))
        {
            Console.WriteLine("FAILED: Paddle-Signature header is missing.");
            return false;
        }

        // 4. Parse signature header
        var parts = header
            .Split(';')
            .Select(x => x.Trim().Split('=', 2))
            .Where(x => x.Length == 2)
            .ToArray();

        var ts = parts
            .FirstOrDefault(x => x[0] == "ts")?[1];

        var signatures = parts
            .Where(x => x[0] == "h1")
            .ToArray();

        Console.WriteLine($"Timestamp: {ts}");
        Console.WriteLine($"Signature count: {signatures.Length}");

        // 5. Timestamp validation
        if (!long.TryParse(ts, out var stamp))
        {
            Console.WriteLine("FAILED: Invalid timestamp.");
            return false;
        }

        var currentStamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        var difference = Math.Abs((decimal)currentStamp - stamp);

        Console.WriteLine($"Server UTC: {DateTimeOffset.UtcNow:O}");
        Console.WriteLine($"Server timestamp: {currentStamp}");
        Console.WriteLine($"Paddle timestamp: {stamp}");
        Console.WriteLine($"Time difference: {difference} seconds");
        Console.WriteLine("Allowed tolerance: 5 seconds");

        if (difference > 5)
        {
            Console.WriteLine("FAILED: Timestamp tolerance exceeded.");
            return false;
        }

        Console.WriteLine("PASSED: Timestamp validation.");

        // 6. Build signed payload
        var prefix = Encoding.UTF8.GetBytes(ts + ":");

        var data = new byte[prefix.Length + body.Length];

        prefix.CopyTo(data, 0);
        body.CopyTo(data, prefix.Length);

        // 7. Calculate HMAC-SHA256
        var hash = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(Settings.WebhookSecret),
            data);

        Console.WriteLine("HMAC-SHA256 calculated.");

        // 8. Compare signatures
        foreach (var part in signatures)
        {
            try
            {
                var receivedHash = Convert.FromHexString(part[1]);

                var matches = CryptographicOperations.FixedTimeEquals(
                    hash,
                    receivedHash);

                Console.WriteLine($"Signature matches: {matches}");

                if (matches)
                {
                    Console.WriteLine("SUCCESS: Webhook signature verified.");
                    Console.WriteLine("========================================");

                    return true;
                }
            }
            catch (FormatException)
            {
                Console.WriteLine("FAILED: Invalid signature format.");
            }
        }

        Console.WriteLine("FAILED: No matching HMAC signature.");
        Console.WriteLine("========================================");

        return false;
    }

    public async Task ReceiveAsync(
    byte[] body,
    CancellationToken ct)
    {
        Console.WriteLine("");
        Console.WriteLine("========================================");
        Console.WriteLine("PADDLE WEBHOOK PROCESSING STARTED");
        Console.WriteLine("========================================");

        // 1. Parse JSON
        using var json = JsonDocument.Parse(body);

        var root = json.RootElement;

        Console.WriteLine("PASSED: JSON parsed successfully.");
        Console.WriteLine($"Root type: {root.ValueKind}");

        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException(
                "Webhook root must be a JSON object.");
        }

        // 2. Display root property names
        Console.WriteLine("JSON root properties:");

        foreach (var property in root.EnumerateObject())
        {
            Console.WriteLine(
                $" - {property.Name}: {property.Value.ValueKind}");
        }

        // 3. Validate event ID
        if (!root.TryGetProperty("event_id", out var eventIdNode)
            || eventIdNode.ValueKind != JsonValueKind.String)
        {
            throw new JsonException(
                "Missing or invalid event_id.");
        }

        var eventId = eventIdNode.GetString();

        if (string.IsNullOrWhiteSpace(eventId))
        {
            throw new JsonException("event_id is empty.");
        }

        Console.WriteLine($"Event ID: {eventId}");

        // 4. Validate event type
        if (!root.TryGetProperty("event_type", out var eventTypeNode)
            || eventTypeNode.ValueKind != JsonValueKind.String)
        {
            throw new JsonException(
                "Missing or invalid event_type.");
        }

        var eventType = eventTypeNode.GetString();

        if (string.IsNullOrWhiteSpace(eventType))
        {
            throw new JsonException("event_type is empty.");
        }

        Console.WriteLine($"Event type: {eventType}");

        // 5. Validate occurred_at
        if (!root.TryGetProperty("occurred_at", out var occurredAtNode)
            || occurredAtNode.ValueKind != JsonValueKind.String
            || !occurredAtNode.TryGetDateTimeOffset(out var occurredAt))
        {
            throw new JsonException(
                "Missing or invalid occurred_at.");
        }

        Console.WriteLine($"Occurred UTC: {occurredAt:O}");

        // 6. Create event contract
        var evt = new PaddleEvent(
            eventId,
            eventType,
            occurredAt,
            Encoding.UTF8.GetString(body));

        Console.WriteLine("PASSED: PaddleEvent created.");
        Console.WriteLine($"Environment: {Settings.Environment}");

        // 7. Store event
        Console.WriteLine("Calling repository.StoreAsync()...");

        await repository.StoreAsync(
            Settings.Environment,
            evt,
            ct);

        Console.WriteLine("SUCCESS: repository.StoreAsync() completed.");
        Console.WriteLine("========================================");
    }


}
