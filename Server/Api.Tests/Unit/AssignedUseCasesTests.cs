// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.BacTwin.Api.Services;
using Gaeco.BacTwin.Domain.Graph;
using Gaeco.Graph.Contracts;
using Gaeco.Graph.Projection;
using Gaeco.UseCase.Projection;

namespace Gaeco.BacTwin.Api.Tests.Unit;

/// <summary>Which use case a request works in: only one assigned to the app.</summary>
public class AssignedUseCasesTests
{
    private static readonly Guid First = Guid.NewGuid();
    private static readonly Guid Second = Guid.NewGuid();

    private static GraphProjectionProgress Progress(bool listed, params Guid[] useCases) =>
        new() { Listed = listed, Topics = useCases.ToDictionary(GraphTopics.Current, _ => new GraphTopicProgress()) };

    [Fact]
    public void TheRequestedUseCase_IsUsedWhenAssigned() =>
        AssignedUseCases.Choose(Second, Progress(true, First, Second)).UseCaseId.ShouldBe(Second);

    [Fact]
    public void ARequestedUseCaseNotAssigned_IsRefused()
    {
        var choice = AssignedUseCases.Choose(Guid.NewGuid(), Progress(true, First));

        choice.UseCaseId.ShouldBeNull();
        choice.StatusCode.ShouldBe(409);
    }

    [Fact]
    public void WithoutARequest_TheOnlyAssignedUseCaseIsUsed() =>
        AssignedUseCases.Choose(null, Progress(true, First)).UseCaseId.ShouldBe(First);

    [Fact]
    public void WithoutARequest_SeveralAssignedUseCasesNeedAChoice()
    {
        var choice = AssignedUseCases.Choose(null, Progress(true, First, Second));

        choice.UseCaseId.ShouldBeNull();
        choice.StatusCode.ShouldBe(400);
    }

    [Fact]
    public void NoUseCaseAssigned_IsAConflict() =>
        AssignedUseCases.Choose(null, Progress(true)).StatusCode.ShouldBe(409);

    [Fact]
    public void BeforeTheListIsComplete_AnUnknownUseCaseIsNotRefused() =>
        AssignedUseCases.Choose(First, Progress(false)).StatusCode.ShouldBe(503);

    [Fact]
    public async Task AHiddenUseCase_IsNeitherListedNorChosen()
    {
        // Second's topic is no longer visible: its rows stay, but it left the progress.
        var useCases = new AssignedUseCases(new FixedProgress(Progress(true, First)));
        var catalog = new Catalog(new UseCaseInfo(First, "Eins", null), new UseCaseInfo(Second, "Zwei", null));

        var view = await useCases.ListAsync(catalog, CancellationToken.None);

        view.UseCases.Select(u => u.Id).ShouldBe([First]);
        useCases.Choose(Second).StatusCode.ShouldBe(409);
        Should.Throw<UseCaseUnavailableException>(() => useCases.EnsureAssigned(Second)).StatusCode.ShouldBe(409);
    }

    [Fact]
    public void AScopeWithoutUseCase_ThrowsWithTheReason()
    {
        var scope = new GraphScope();
        scope.Unavailable(400, "Bitte wählen.");

        var ex = Should.Throw<UseCaseUnavailableException>(() => scope.UseCaseId);

        ex.StatusCode.ShouldBe(400);
        ex.Message.ShouldBe("Bitte wählen.");
    }

    private sealed class FixedProgress(GraphProjectionProgress current) : IGraphProjectionProgress
    {
        public GraphProjectionProgress Current => current;

        public event EventHandler? Changed { add { } remove { } }
    }

    private sealed class Catalog(params UseCaseInfo[] useCases) : IUseCaseCatalog
    {
        public Task<IReadOnlyList<UseCaseInfo>> GetUseCasesAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<UseCaseInfo>>(useCases);

        public Task<IReadOnlyList<UseCaseInfo>> GetUseCasesAsync(IEnumerable<Guid> useCaseIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<UseCaseInfo>>([.. useCases.Where(u => useCaseIds.Contains(u.UseCaseId))]);

        public Task<UseCaseInfo?> FindUseCaseAsync(Guid useCaseId, CancellationToken cancellationToken) =>
            Task.FromResult(useCases.FirstOrDefault(u => u.UseCaseId == useCaseId));
    }
}
