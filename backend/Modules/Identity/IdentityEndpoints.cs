using Microsoft.AspNetCore.Mvc;

namespace LifeVerse.Api.Modules.Identity;

public static class IdentityEndpoints
{
    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/auth").WithTags("Identity");
        group.MapPost("/register", RegisterAsync).RequireRateLimiting("auth").Produces<AuthResponse>(201).ProducesValidationProblem().ProducesProblem(409);
        group.MapPost("/login", LoginAsync).RequireRateLimiting("auth").Produces<AuthResponse>().ProducesValidationProblem().ProducesProblem(401);
        group.MapPost("/refresh", RefreshAsync).RequireRateLimiting("auth-refresh").Produces<AuthResponse>().ProducesProblem(401);
        group.MapPost("/logout", LogoutAsync).RequireRateLimiting("auth-refresh").Produces(204);
        group.MapPost("/password", ChangePasswordAsync).RequireAuthorization().RequireRateLimiting("auth").Produces(204).ProducesProblem(400).ProducesProblem(401);
        var sessions = group.MapGroup("/sessions").RequireAuthorization();
        sessions.MapGet("", AccountSessions.ListAsync).Produces<List<OpenSession>>().ProducesProblem(401);
        sessions.MapDelete("", AccountSessions.EndOthersAsync).ProducesProblem(401);
        sessions.MapDelete("/{id:guid}", AccountSessions.EndOneAsync).Produces(204).Produces(404).ProducesProblem(401);
        return endpoints;
    }

    private static async Task<IResult> ChangePasswordAsync(ChangePasswordRequest request, HttpContext context, AuthService auth, CancellationToken ct)
    {
        if (!Guid.TryParse(context.User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value, out var user) || !Guid.TryParse(context.User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sid)?.Value, out var session)) return Results.Unauthorized();
        return await auth.ChangePasswordAsync(user, session, request.CurrentPassword, request.NewPassword, ct) switch
        {
            null => Results.NoContent(),
            "wrong_password" => Results.Json(new { error = "wrong_password", message = "A senha atual não confere." }, statusCode: 400),
            "same_password" => Results.Json(new { error = "same_password", message = "A senha nova precisa ser diferente da atual." }, statusCode: 400),
            _ => Results.Json(new { error = "weak_password", message = "A senha precisa de 6 a 128 caracteres, com letra maiúscula, minúscula e número." }, statusCode: 400),
        };
    }

    private static async Task<IResult> RegisterAsync(RegisterRequest request, AuthService auth, HttpContext context, CancellationToken ct)
    {
        var errors = AuthValidation.Validate(request);
        if (errors.Count > 0) return Results.ValidationProblem(errors);
        var result = await auth.RegisterAsync(request, context, ct);
        return result is null
            ? Results.Problem(statusCode: 409, title: "Username or email is already registered.", type: "https://lifeverse.local/problems/account-conflict")
            : Results.Created("/api/v1/users/me", result);
    }

    private static async Task<IResult> LoginAsync(LoginRequest request, AuthService auth, HttpContext context, CancellationToken ct)
    {
        var errors = AuthValidation.Validate(request);
        if (errors.Count > 0) return Results.ValidationProblem(errors);
        var result = await auth.LoginAsync(request, context, ct);
        return result is null
            ? Results.Problem(statusCode: 401, title: "Invalid credentials.", type: "https://lifeverse.local/problems/invalid-credentials")
            : Results.Ok(result);
    }

    private static async Task<IResult> RefreshAsync(RefreshRequest request, AuthService auth, HttpContext context, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken) || request.RefreshToken.Length > 1024) return Results.ValidationProblem(new Dictionary<string, string[]> { ["refreshToken"] = ["A valid refresh token is required."] });
        var result = await auth.RefreshAsync(request.RefreshToken, context, ct);
        return result is null
            ? Results.Problem(statusCode: 401, title: "Refresh token is invalid or expired.", type: "https://lifeverse.local/problems/invalid-session")
            : Results.Ok(result);
    }

    private static async Task<IResult> LogoutAsync(LogoutRequest request, AuthService auth, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(request.RefreshToken)) await auth.LogoutAsync(request.RefreshToken, ct);
        return Results.NoContent();
    }
}
