// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.ComponentModel.DataAnnotations;
using Confluent.Kafka;

namespace Gaeco.BacTwin.Api.Options;

/// <summary>
/// The broker and the login. Topic names, consumer groups and transactional ids are fixed in code: the
/// groups and ids start with the client id, as the broker's ACLs require.
/// </summary>
public class KafkaOptions
{
    public const string SectionName = "Kafka";

    /// <summary>Bootstrap servers (locally <c>gaeco-broker:29092</c> in Docker, <c>localhost:9092</c> from the host).</summary>
    [Required]
    public string Address { get; set; } = string.Empty;

    /// <summary>The Keycloak token endpoint: <c>&lt;keycloak&gt;/realms/&lt;realm&gt;/protocol/openid-connect/token</c>.</summary>
    public string? TokenEndpoint { get; set; }

    /// <summary>The service's client (<see cref="AppClient.IdKey"/>); the broker lets it use only groups and ids starting with it.</summary>
    public string? ClientId { get; set; }

    /// <summary>The secret of <see cref="ClientId"/> (<see cref="AppClient.SecretKey"/>).</summary>
    public string? ClientSecret { get; set; }

    /// <summary>A consumer group or transactional id of the service: the client id, a dot and the purpose.</summary>
    public string IdFor(string purpose) => $"{ClientId ?? "app-bac-twin"}.{purpose}";

    /// <summary>
    /// Adds the login to the broker: an access token of the client's service account with the scope
    /// <c>kafka</c>. Without a client id nothing is added (a test broker without login).
    /// </summary>
    public void ApplyLogin(ClientConfig config)
    {
        if (string.IsNullOrEmpty(ClientId))
            return;

        config.SecurityProtocol = SecurityProtocol.SaslPlaintext;
        config.SaslMechanism = SaslMechanism.OAuthBearer;
        config.SaslOauthbearerMethod = SaslOauthbearerMethod.Oidc;
        config.SaslOauthbearerTokenEndpointUrl = TokenEndpoint;
        config.SaslOauthbearerClientId = ClientId;
        config.SaslOauthbearerClientSecret = ClientSecret;
        config.SaslOauthbearerScope = "kafka";
    }
}

/// <summary>
/// Keycloak. Issuer and metadata URL are kept apart (local-e2e FINDINGS F1): inside docker the
/// metadata/JWKS come from <c>http://keycloak-server:8080/realms/gaeco</c> while tokens carry the
/// browser-facing issuer <c>http://localhost:9345/realms/gaeco</c>.
/// </summary>
public class KeycloakOptions
{
    public const string SectionName = "Keycloak";

    /// <summary>Base URL used to fetch metadata and signing keys, e.g. <c>http://keycloak-server:8080</c>.</summary>
    [Required]
    public string ServerUrl { get; set; } = string.Empty;

    [Required]
    public string Realm { get; set; } = "gaeco";

    /// <summary>The expected token issuer. Empty: <see cref="RealmUrl"/>.</summary>
    public string? Authority { get; set; }

    /// <summary>Additional accepted issuers (comma separated).</summary>
    public string? AdditionalIssuers { get; set; }

    /// <summary>False only for tests and local experiments: every endpoint becomes anonymous.</summary>
    public bool RequireAuthentication { get; set; } = true;

    /// <summary>
    /// The service's client (<see cref="AppClient.IdKey"/>): a user token must name it in <c>aud</c> and carry
    /// its role <c>user</c>.
    /// </summary>
    public string ClientId { get; set; } = string.Empty;

    public string RealmUrl => $"{ServerUrl.TrimEnd('/')}/realms/{Realm}";

    public IEnumerable<string> ValidIssuers()
    {
        if (!string.IsNullOrWhiteSpace(Authority))
            yield return Authority.TrimEnd('/');
        yield return RealmUrl;
        foreach (var issuer in (AdditionalIssuers ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            yield return issuer.TrimEnd('/');
    }
}

public class PostgresOptions
{
    public const string SectionName = "Database";

    public string Host { get; set; } = "localhost";

    [Range(1, 65535)]
    public int Port { get; set; } = 5432;

    [Required]
    public string Name { get; set; } = "bactwin";

    [Required]
    public string User { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;

    public string ConnectionString =>
        $"Host={Host};Port={Port};Database={Name};Username={User};Password={Password}";
}
