// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Security.Claims;
using Gaeco.BacTwin.Api.Options;
using Gaeco.BacTwin.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Gaeco.BacTwin.Api.Extensions;

public static class ServiceExtensions
{
    /// <summary>
    /// JWT bearer against Keycloak. Metadata/JWKS are fetched from <see cref="KeycloakOptions.ServerUrl"/>
    /// (reachable from the container), the issuer is checked against <see cref="KeycloakOptions.Authority"/>
    /// (what the browser-facing Keycloak writes into the token). A token must name the service's client in
    /// <c>aud</c>, and every endpoint needs its client role <c>user</c> (the plugin token of a user who may open the app);
    /// those with <see cref="ClientRoleRequirement.AdminPolicy"/> need the role <c>admin</c> instead.
    /// </summary>
    public static IServiceCollection AddKeycloakAuthentication(this IServiceCollection services, IHostEnvironment environment)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<KeycloakOptions>>((bearer, keycloak) =>
            {
                var options = keycloak.Value;
                bearer.RequireHttpsMetadata = environment.IsProduction() && options.RealmUrl.StartsWith("https", StringComparison.OrdinalIgnoreCase);
                bearer.IncludeErrorDetails = true;
                bearer.MetadataAddress = $"{options.RealmUrl}/.well-known/openid-configuration";
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateAudience = true,
                    ValidAudience = options.ClientId,
                    ValidateIssuer = true,
                    ValidIssuers = [.. options.ValidIssuers()],
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    NameClaimType = "preferred_username",
                };
            });

        services.AddSingleton<IAuthorizationHandler, ClientRoleHandler>();
        services.AddAuthorization(o =>
        {
            o.DefaultPolicy = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser()
                .AddRequirements(new ClientRoleRequirement(ClientRoleRequirement.UserRole))
                .Build();
            o.AddPolicy(ClientRoleRequirement.AdminPolicy, policy => policy
                .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser()
                .AddRequirements(new ClientRoleRequirement(ClientRoleRequirement.AdminRole)));
        });
        return services;
    }

    public static IServiceCollection AddPostgres(this IServiceCollection services) =>
        services.AddDbContext<BactwinDbContext>((provider, builder) =>
            builder.UseNpgsql(provider.GetRequiredService<IOptions<PostgresOptions>>().Value.ConnectionString));
}

/// <summary>A client role of the service's own client in the token's <c>resource_access</c> claim.</summary>
public sealed record ClientRoleRequirement(string Role) : IAuthorizationRequirement
{
    /// <summary>The platform role of every client with a plugin: may open the app.</summary>
    public const string UserRole = "user";

    /// <summary>
    /// Declared by the label <c>app.client.role.admin</c> (the group Admin holds it): may change the operator
    /// specifications and sees the errors of the graph projection.
    /// </summary>
    public const string AdminRole = "admin";

    /// <summary>The policy of the endpoints that need <see cref="AdminRole"/>.</summary>
    public const string AdminPolicy = "BactwinAdmin";
}

public sealed class ClientRoleHandler(IOptionsMonitor<KeycloakOptions> keycloak) : AuthorizationHandler<ClientRoleRequirement>
{
    public const string ResourceAccessClaim = "resource_access";

    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ClientRoleRequirement requirement)
    {
        if (HasClientRole(context.User, keycloak.CurrentValue.ClientId, requirement.Role))
            context.Succeed(requirement);
        return Task.CompletedTask;
    }

    /// <summary>Whether the user's token lists <paramref name="role"/> for <paramref name="clientId"/>.</summary>
    public static bool HasClientRole(ClaimsPrincipal user, string clientId, string role) =>
        user.FindAll(ResourceAccessClaim).Any(c => HasRole(c.Value, clientId, role));

    /// <summary>Whether the <c>resource_access</c> JSON lists <paramref name="role"/> for <paramref name="clientId"/>.</summary>
    public static bool HasRole(string resourceAccess, string clientId, string role)
    {
        try
        {
            using var json = System.Text.Json.JsonDocument.Parse(resourceAccess);
            return json.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
                   && json.RootElement.TryGetProperty(clientId, out var client)
                   && client.ValueKind == System.Text.Json.JsonValueKind.Object
                   && client.TryGetProperty("roles", out var roles)
                   && roles.ValueKind == System.Text.Json.JsonValueKind.Array
                   && roles.EnumerateArray().Any(r => r.ValueKind == System.Text.Json.JsonValueKind.String && r.GetString() == role);
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }
}
