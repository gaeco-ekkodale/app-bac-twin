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
using Gaeco.BacTwin.Domain.Bactwin;

namespace Gaeco.BacTwin.Api.Tests.Unit;

/// <summary>What a stored operator specification may contain.</summary>
public class OperatorSpecProblemsTests
{
    private static IReadOnlyList<string> ProblemsWith(string characters)
    {
        var spec = OperatorSpecification.AmevExample();
        return OperatorSpecService.Problems(spec with { OrtsBlocks = [spec.OrtsBlocks[0] with { Characters = characters }] });
    }

    [Fact]
    public void TheAmevExample_HasNoProblems() =>
        OperatorSpecService.Problems(OperatorSpecification.AmevExample()).ShouldBeEmpty();

    [Theory]
    [InlineData("A-Za-z0-9")]
    [InlineData("A-Z0-9.")]
    [InlineData("A-ZÄÖÜ0-9-")]
    public void PlainCharacterClasses_AreAccepted(string characters) =>
        ProblemsWith(characters).ShouldBeEmpty();

    [Theory]
    // Each would turn ^[...]+$ into a pattern of its own, e.g. one with catastrophic backtracking.
    [InlineData("a](a|aa)*[b")]
    [InlineData(@"A-Z\d")]
    [InlineData("^0-9")]
    [InlineData("A-Z-[AEIOU]")]
    [InlineData("")]
    public void CharactersThatLeaveTheClass_AreRejected(string characters) =>
        ProblemsWith(characters).ShouldHaveSingleItem().ShouldContain("Zeichenbereich");
}
