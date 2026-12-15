// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.BacTwin.Domain.Graph;
using Gaeco.Graph.Projection;
using Gaeco.UseCase.Projection;

namespace Gaeco.BacTwin.Api.Services;

public sealed record UseCaseItem(Guid Id, string? Name);

/// <summary>The use cases assigned to the app; <c>Listed</c>: the list is complete.</summary>
public sealed record UseCasesView(bool Listed, IReadOnlyList<UseCaseItem> UseCases);

/// <summary>The use case a request works in, or why there is none.</summary>
public readonly record struct UseCaseChoice(Guid? UseCaseId, int StatusCode, string? Problem)
{
    public static UseCaseChoice Of(Guid useCaseId) => new(useCaseId, 200, null);

    public static UseCaseChoice Fail(int statusCode, string problem) => new(null, statusCode, problem);
}

/// <summary>
/// The use cases assigned to the app in PlatformConfig: the ones whose graph the projection reads
/// (<see cref="GraphProjectionProgress.UseCases"/>), and the only ones the app may write to.
/// </summary>
public sealed class AssignedUseCases(IGraphProjectionProgress progress)
{
    /// <summary>The request header naming the use case the app works in.</summary>
    public const string Header = "X-Use-Case";

    private const string StillListing = "Die BACtwin zugeordneten Use Cases werden noch gelesen, bitte gleich noch einmal versuchen.";

    /// <summary>
    /// The requested use case if it is assigned; without a request the only one assigned. Otherwise the
    /// status and message for the app.
    /// </summary>
    public static UseCaseChoice Choose(Guid? requested, GraphProjectionProgress current)
    {
        var assigned = current.UseCases;
        if (requested is { } useCaseId)
            return assigned.Contains(useCaseId) ? UseCaseChoice.Of(useCaseId)
                : current.Listed ? UseCaseChoice.Fail(409, $"Der Use Case {useCaseId} ist BACtwin nicht zugeordnet.")
                : UseCaseChoice.Fail(503, StillListing);

        return assigned.Count switch
        {
            1 => UseCaseChoice.Of(assigned.First()),
            > 1 => UseCaseChoice.Fail(400, "BACtwin sind mehrere Use Cases zugeordnet: bitte einen wählen."),
            _ => current.Listed
                ? UseCaseChoice.Fail(409, "BACtwin ist kein Use Case zugeordnet. Die Zuordnung nimmt ein Admin in PlatformConfig vor.")
                : UseCaseChoice.Fail(503, StillListing),
        };
    }

    public UseCaseChoice Choose(Guid? requested) => Choose(requested, progress.Current);

    /// <summary>Throws <see cref="UseCaseUnavailableException"/> unless the use case is assigned now.</summary>
    public void EnsureAssigned(Guid useCaseId)
    {
        if (!progress.Current.UseCases.Contains(useCaseId))
            throw new UseCaseUnavailableException(409, $"Der Use Case {useCaseId} ist BACtwin nicht zugeordnet; die Änderung wurde nicht gesendet.");
    }

    /// <summary>The assigned use cases with their names (null while the use case projection lacks one), ordered by name.</summary>
    public async Task<UseCasesView> ListAsync(IUseCaseCatalog catalog, CancellationToken cancellationToken)
    {
        var current = progress.Current;
        var ids = current.UseCases.ToList();
        var names = (await catalog.GetUseCasesAsync(ids, cancellationToken)).ToDictionary(u => u.UseCaseId, u => u.Name);
        return new UseCasesView(current.Listed,
        [
            .. ids.Select(id => new UseCaseItem(id, names.GetValueOrDefault(id)))
                .OrderBy(u => u.Name ?? "￿", StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(u => u.Id),
        ]);
    }
}
