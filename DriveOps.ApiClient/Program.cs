using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

if (args.Length != 1 || !Uri.TryCreate(args[0], UriKind.Absolute, out var baseUri) ||
    baseUri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(baseUri.UserInfo))
{
    Console.Error.WriteLine("Usage: DriveOps.ApiClient <https://server:port/>");
    return 1;
}

using var handler = new HttpClientHandler { CookieContainer = new CookieContainer(), AllowAutoRedirect = false };
using var client = new HttpClient(handler) { BaseAddress = new Uri(baseUri.GetLeftPart(UriPartial.Authority) + "/") };
try
{
    Console.Write("Sign in or register (login/register): ");
    var authAction = Console.ReadLine()?.Trim().ToLowerInvariant();
    HttpResponseMessage authResponse;
    if (authAction == "register")
    {
        var fullName = Prompt("Full name: ");
        var email = Prompt("Email: ");
        Console.Write("Password: "); var password = ReadPassword();
        Console.Write("Confirm password: "); var confirmPassword = ReadPassword();
        authResponse = await client.PostAsJsonAsync("api/account/register", new { fullName, email, password, confirmPassword });
    }
    else
    {
        var email = Prompt("Email: ");
        Console.Write("Password: "); var password = ReadPassword();
        authResponse = await client.PostAsJsonAsync("api/account/login", new { email, password });
    }
    using (authResponse)
        if (!authResponse.IsSuccessStatusCode)
        {
            Console.Error.WriteLine($"Authentication failed (HTTP {(int)authResponse.StatusCode}): {await authResponse.Content.ReadAsStringAsync()}");
            return 1;
        }

    while (true)
    {
        Console.Write("Command (list, details, create, update, delete, bookings, booking-details, book, cancel, booking-status, drivers, driver-details, driver-create, driver-update, driver-delete, fuel-logs, fuel-details, fuel-create, fuel-update, fuel-delete, maintenance, maintenance-details, maintenance-create, maintenance-update, maintenance-delete, dashboard, reports, settings, update-settings, logout, quit): ");
        var command = Console.ReadLine()?.Trim().ToLowerInvariant();
        if (command is null or "quit") return 0;
        if (command == "dashboard") { await SendAsync(HttpMethod.Get, "api/dashboard"); continue; }
        if (command == "reports") { await SendAsync(HttpMethod.Get, "api/reports"); continue; }
        if (command == "settings") { await SendAsync(HttpMethod.Get, "api/account/settings"); continue; }
        if (command == "update-settings")
        {
            var fullName = Prompt("Full name: ");
            var email = Prompt("Email: ");
            Console.Write("Current password (blank to keep): "); var currentPassword = ReadPassword();
            Console.Write("New password (blank to keep): "); var newPassword = ReadPassword();
            var confirmNewPassword = string.IsNullOrEmpty(newPassword) ? null : ReadHiddenPrompt("Confirm new password: ");
            await SendAsync(HttpMethod.Put, "api/account/settings", new
            {
                fullName, email,
                currentPassword = string.IsNullOrEmpty(currentPassword) ? null : currentPassword,
                newPassword = string.IsNullOrEmpty(newPassword) ? null : newPassword,
                confirmNewPassword
            });
            continue;
        }
        if (command == "logout")
        {
            await SendAsync(HttpMethod.Post, "api/account/logout", new { });
            return 0;
        }
        if (command == "bookings") { await SendAsync(HttpMethod.Get, "api/bookings"); continue; }
        if (command == "booking-details")
        {
            var id = PromptInt("Booking ID: ");
            await SendAsync(HttpMethod.Get, $"api/bookings/{id}");
            continue;
        }
        if (command == "book")
        {
            var vehicleId = PromptInt("Vehicle ID: ");
            var purpose = Prompt("Purpose: ");
            var startAt = PromptDate("Start (ISO 8601): ");
            var endAt = PromptDate("End (ISO 8601): ");
            await SendAsync(HttpMethod.Post, "api/bookings", new { vehicleId, purpose, startAt, endAt });
            continue;
        }
        if (command is "cancel" or "booking-status")
        {
            var id = PromptInt("Booking ID: ");
            if (command == "cancel") await SendAsync(HttpMethod.Post, $"api/bookings/{id}/cancel", new { });
            else await SendAsync(HttpMethod.Put, $"api/bookings/{id}/status", new { status = Prompt("Status (Approved/Cancelled): ") });
            continue;
        }
        if (command == "list")
        {
            var search = Prompt("Search (blank for all): ");
            var path = "api/vehicles" + (string.IsNullOrWhiteSpace(search) ? "" : "?search=" + Uri.EscapeDataString(search));
            await SendAsync(HttpMethod.Get, path);
            continue;
        }
        if (command is "drivers" or "fuel-logs" or "maintenance")
        {
            var endpoint = command switch { "drivers" => "api/drivers", "fuel-logs" => "api/fuel-logs", _ => "api/maintenance" };
            await SendAsync(HttpMethod.Get, endpoint);
            continue;
        }

        if (command is "driver-details" or "fuel-details" or "maintenance-details")
        {
            var id = PromptInt("Record ID: ");
            var endpoint = command switch { "driver-details" => "api/drivers", "fuel-details" => "api/fuel-logs", _ => "api/maintenance" };
            await SendAsync(HttpMethod.Get, $"{endpoint}/{id}");
            continue;
        }

        if (command is "driver-create" or "driver-update" or "driver-delete")
        {
            var create = command == "driver-create";
            var id = create ? 0 : PromptInt("Driver ID: ");
            if (command == "driver-delete") { await SendAsync(HttpMethod.Delete, $"api/drivers/{id}"); continue; }
            var request = new { fullName = Prompt("Full name: "), email = Prompt("Email: "), phone = Prompt("Phone (optional): "), licenseNumber = Prompt("License number: "), licenseExpiry = PromptDate("License expiry (ISO 8601): "), status = Prompt("Status: ") };
            await SendAsync(create ? HttpMethod.Post : HttpMethod.Put, create ? "api/drivers" : $"api/drivers/{id}", request);
            continue;
        }

        if (command is "fuel-create" or "fuel-update" or "fuel-delete")
        {
            var create = command == "fuel-create";
            var id = create ? 0 : PromptInt("Fuel log ID: ");
            if (command == "fuel-delete") { await SendAsync(HttpMethod.Delete, $"api/fuel-logs/{id}"); continue; }
            var request = new { vehicleId = PromptInt("Vehicle ID: "), fuelDate = PromptDate("Fuel date (ISO 8601): "), litres = PromptDecimal("Litres: "), totalCost = PromptDecimal("Total cost: ") };
            await SendAsync(create ? HttpMethod.Post : HttpMethod.Put, create ? "api/fuel-logs" : $"api/fuel-logs/{id}", request);
            continue;
        }

        if (command is "maintenance-create" or "maintenance-update" or "maintenance-delete")
        {
            var create = command == "maintenance-create";
            var id = create ? 0 : PromptInt("Maintenance record ID: ");
            if (command == "maintenance-delete") { await SendAsync(HttpMethod.Delete, $"api/maintenance/{id}"); continue; }
            var request = new { vehicleId = PromptInt("Vehicle ID: "), title = Prompt("Title: "), notes = Prompt("Notes (optional): "), serviceDate = PromptDate("Service date (ISO 8601): "), cost = PromptDecimal("Cost: "), status = Prompt("Status: ") };
            await SendAsync(create ? HttpMethod.Post : HttpMethod.Put, create ? "api/maintenance" : $"api/maintenance/{id}", request);
            continue;
        }

        if (command is "details" or "create" or "update" or "delete")
        {
            var create = command == "create";
            var id = create ? 0 : PromptInt("Vehicle ID: ");
            if (command == "details") { await SendAsync(HttpMethod.Get, $"api/vehicles/{id}"); continue; }
            if (command == "delete") { await SendAsync(HttpMethod.Delete, $"api/vehicles/{id}"); continue; }
            var request = new { make = Prompt("Make: "), model = Prompt("Model: "), registrationNumber = Prompt("Registration number: "), manufactureYear = PromptInt("Manufacture year: "), currentMileage = PromptInt("Current mileage: "), status = Prompt("Status: ") };
            await SendAsync(create ? HttpMethod.Post : HttpMethod.Put, create ? "api/vehicles" : $"api/vehicles/{id}", request);
            continue;
        }

        Console.WriteLine("Unknown command.");
    }
}
catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
{
    Console.Error.WriteLine($"API request failed: {ex.Message}");
    return 1;
}

async Task SendAsync(HttpMethod method, string path, object? body = null)
{
    using var request = new HttpRequestMessage(method, path);
    if (body is not null) request.Content = JsonContent.Create(body);
    using var response = await client.SendAsync(request);
    var content = await response.Content.ReadAsStringAsync();
    if (!response.IsSuccessStatusCode)
    {
        Console.WriteLine($"Request failed (HTTP {(int)response.StatusCode}): {content}");
        return;
    }
    if (string.IsNullOrWhiteSpace(content))
    {
        Console.WriteLine($"Success (HTTP {(int)response.StatusCode}).");
        return;
    }
    using var json = JsonDocument.Parse(content);
    Console.WriteLine(JsonSerializer.Serialize(json.RootElement, new JsonSerializerOptions { WriteIndented = true }));
}

static string Prompt(string label)
{
    Console.Write(label);
    return Console.ReadLine() ?? string.Empty;
}

static int PromptInt(string label) => int.TryParse(Prompt(label), out var value) ? value : 0;
static decimal PromptDecimal(string label) => decimal.TryParse(Prompt(label), System.Globalization.NumberStyles.Number,
    System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : 0m;
static DateTime PromptDate(string label) => DateTime.TryParse(Prompt(label), System.Globalization.CultureInfo.InvariantCulture,
    System.Globalization.DateTimeStyles.RoundtripKind, out var value) ? value : default;
static string ReadHiddenPrompt(string label)
{
    Console.Write(label);
    return ReadPassword();
}

static string ReadPassword()
{
    if (Console.IsInputRedirected) return Console.ReadLine() ?? string.Empty;
    var password = new StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter) break;
        if (key.Key == ConsoleKey.Backspace)
        {
            if (password.Length > 0) password.Length--;
        }
        else if (!char.IsControl(key.KeyChar)) password.Append(key.KeyChar);
    }
    Console.WriteLine();
    return password.ToString();
}
