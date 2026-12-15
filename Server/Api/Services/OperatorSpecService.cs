// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text.Json;
using System.Text.Json.Serialization;
using Gaeco.BacTwin.Domain.Bactwin;
using Gaeco.BacTwin.Domain.Graph;
using Gaeco.BacTwin.Domain.Models;
using Gaeco.BacTwin.Domain.Repositories;

namespace Gaeco.BacTwin.Api.Services;

public sealed record PortfolioSpec(string PortfolioKey, string? PortfolioName, bool Stored, OperatorSpecification Specification);

/// <summary>
/// The operator specification per portfolio (PBI 9829), stored in the app database (decision
/// 2026-10-28). A portfolio without its own specification uses the default one, and the default
/// is the AMEV example of library 1, sheet 4.1, until someone stores another.
/// </summary>
public class OperatorSpecService(
    IOperatorSpecRepository specs,
    IProjectionRepository projection,
    GraphVocabulary vocabulary,
    TimeProvider clock)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>What <see cref="OrtsBlock.Characters"/> may contain.</summary>
    private static readonly System.Text.RegularExpressions.Regex SafeCharacters = new(@"^[\p{L}\p{N}.\-]+$");

    /// <summary>The specification that applies to the portfolio key.</summary>
    public async Task<OperatorSpecification> ForPortfolioAsync(string portfolioKey, CancellationToken cancellationToken)
    {
        var record = await specs.GetAsync(portfolioKey, cancellationToken)
                     ?? await specs.GetAsync(OperatorSpecification.DefaultKey, cancellationToken);
        var spec = record is null
            ? OperatorSpecification.AmevExample()
            : JsonSerializer.Deserialize<OperatorSpecification>(record.Json, Json) ?? OperatorSpecification.AmevExample();
        return spec with { PortfolioKey = portfolioKey };
    }

    /// <summary>The default and one entry per portfolio of the use case.</summary>
    public async Task<IReadOnlyList<PortfolioSpec>> ListAsync(CancellationToken cancellationToken)
    {
        var stored = (await specs.GetAllAsync(cancellationToken)).Select(r => r.PortfolioKey).ToHashSet();
        var result = new List<PortfolioSpec>
        {
            new(OperatorSpecification.DefaultKey, "Standard (alle Portfolios ohne eigene Vorgabe)", stored.Contains(OperatorSpecification.DefaultKey),
                await ForPortfolioAsync(OperatorSpecification.DefaultKey, cancellationToken)),
        };
        foreach (var portfolio in (await projection.GetNodesByClassificationAsync([vocabulary.PortfolioClass], cancellationToken))
                 .OrderBy(p => p.Name, NaturalComparer.Instance))
        {
            var key = portfolio.Id.ToString();
            result.Add(new PortfolioSpec(key, portfolio.Name, stored.Contains(key), await ForPortfolioAsync(key, cancellationToken)));
        }

        return result;
    }

    /// <summary>Whether the key is <see cref="OperatorSpecification.DefaultKey"/> or the node id of a portfolio of the use case.</summary>
    public async Task<bool> IsPortfolioKeyAsync(string portfolioKey, CancellationToken cancellationToken) =>
        portfolioKey == OperatorSpecification.DefaultKey
        || (Guid.TryParseExact(portfolioKey, "D", out var id) && id.ToString() == portfolioKey
            && (await projection.GetNodeAsync(id, cancellationToken))?.ClassificationIdentifier == vocabulary.PortfolioClass);

    public async Task<OperatorSpecification> SaveAsync(string portfolioKey, OperatorSpecification spec, string? actor, CancellationToken cancellationToken)
    {
        var normalized = spec with { PortfolioKey = portfolioKey };
        await specs.SaveAsync(new OperatorSpecRecord
        {
            PortfolioKey = portfolioKey,
            Json = JsonSerializer.Serialize(normalized, Json),
            UpdatedBy = actor,
            UpdatedAt = clock.GetUtcNow(),
        }, cancellationToken);
        return normalized;
    }

    /// <summary>Structural problems of a specification (before it is stored).</summary>
    public static IReadOnlyList<string> Problems(OperatorSpecification spec)
    {
        var problems = new List<string>();
        if (spec.OrtsBlocks.Count == 0)
            problems.Add("Mindestens ein Orts-BAS-Block ist nötig.");
        foreach (var (block, i) in spec.OrtsBlocks.Select((b, i) => (b, i)))
        {
            if (string.IsNullOrWhiteSpace(block.Label))
                problems.Add($"Block {i + 1}: Bezeichnung fehlt.");
            if (block.MaxLength is < 1 or > 23)
                problems.Add($"Block {i + 1}: Länge muss zwischen 1 und 23 liegen.");
            // The checks build ^[Characters]+$ from it: letters, digits, '.' and '-' for ranges keep it a plain
            // character class (no ']', '[' or '\' to leave it, so no backtracking pattern).
            if (block.Characters is not { Length: > 0 and <= 64 } characters || !SafeCharacters.IsMatch(characters))
            {
                problems.Add($"Block {i + 1}: Zeichenbereich '{block.Characters}' ist ungültig (erlaubt: Buchstaben, Ziffern, '.', '-' für Bereiche).");
                continue;
            }

            try
            {
                _ = new System.Text.RegularExpressions.Regex($"^[{characters}]+$");
            }
            catch (ArgumentException)
            {
                problems.Add($"Block {i + 1}: Zeichenbereich '{block.Characters}' ist ungültig.");
            }
        }

        if (spec.MaxOrtsLength is < 1 or > 40)
            problems.Add("Orts-BAS-Länge muss zwischen 1 und 40 liegen.");
        if (spec.FunctionNumberDigits is not (1 or 2))
            problems.Add("Nummerierung: 1 oder 2 Stellen.");
        if (spec.MaxTotalLength < 20)
            problems.Add("Gesamtlänge ist zu klein.");
        if (spec.Separator != "_")
            problems.Add("AMEV verlangt '_' als Blocktrenner.");
        return problems;
    }
}
