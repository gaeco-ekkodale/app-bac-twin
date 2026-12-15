// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

namespace Gaeco.BacTwin.Domain.Bactwin;

/// <summary>Where the suggestion for an Orts-BAS block comes from (the parent chain in the graph).</summary>
public enum OrtsSource
{
    /// <summary>Nothing to suggest; the user types the value (e.g. information source, ASP).</summary>
    Free,

    /// <summary><c>ibpdi:Portfolio</c> name.</summary>
    Portfolio,

    /// <summary><c>ibpdi:Building</c> BuildingCode, else the building name.</summary>
    BuildingCode,

    /// <summary>Storey number (from the storey name) followed by the space name: AMEV "Montageort" (04yyzz).</summary>
    StoreySpace,

    /// <summary>Storey number only.</summary>
    Storey,

    /// <summary>Space name only.</summary>
    Space,
}

/// <summary>One block of the Orts-BAS (AMEV sheet 27, items 4-6; sheet 4.3: Liegenschaft, Gebäude, Gebäudeteil, Montageort, ASP).</summary>
public sealed record OrtsBlock
{
    public string Label { get; init; } = string.Empty;

    /// <summary>Maximum number of characters of the block.</summary>
    public int MaxLength { get; init; } = 6;

    /// <summary>When true the block must have exactly <see cref="MaxLength"/> characters.</summary>
    public bool FixedLength { get; init; }

    /// <summary>Allowed characters as a regex character class body, e.g. <c>A-Z0-9</c>.</summary>
    public string Characters { get; init; } = "A-Za-z0-9";

    public bool Required { get; init; } = true;

    public OrtsSource Source { get; init; } = OrtsSource.Free;

    /// <summary>Value proposed when <see cref="Source"/> is <see cref="OrtsSource.Free"/>.</summary>
    public string? Default { get; init; }
}

/// <summary>How the trade (block 1) is written (sheet 27 item 9).</summary>
public enum GewerkFormat
{
    /// <summary>Cost group DIN 276-1, three digits (AMEV recommendation), e.g. 480.</summary>
    Numeric,

    /// <summary>VDI 3814 abbreviation, three letters, e.g. GAA.</summary>
    Vdi,

    /// <summary>One letter (shortened BAS), e.g. A.</summary>
    Letter,
}

/// <summary>How the extension (block 8) is attached (sheet 27 item 12; UC-6 2.7: PDF and library differ).</summary>
public enum ExtensionVariant
{
    /// <summary><c>…_MW~01_TL</c>: own block with separator (PDF table 2, sheet 4.1).</summary>
    Separate,

    /// <summary><c>…_MW~01TL</c>: directly after the function number (library 1, sheet 2).</summary>
    Appended,
}

/// <summary>
/// The operator specification (Betreibervorgabe, AMEV library 3, sheet 27) of one portfolio: what the
/// Orts-BAS looks like and which variant of the BACtwin-BAS syntax applies. Drives the checks and the
/// composition of the BAS.
/// </summary>
public sealed record OperatorSpecification
{
    /// <summary>The <c>ibpdi:Portfolio</c> node the specification belongs to; <see cref="DefaultKey"/> for all others.</summary>
    public string PortfolioKey { get; init; } = DefaultKey;

    public string Name { get; init; } = "AMEV-Beispiel (Bibliothek 1, Blatt 4.1)";

    public IReadOnlyList<OrtsBlock> OrtsBlocks { get; init; } = [];

    /// <summary>Separator between the blocks (AMEV: underscore).</summary>
    public string Separator { get; init; } = "_";

    /// <summary>Maximum length of the Orts-BAS including separators (sheet 27 item 5).</summary>
    public int MaxOrtsLength { get; init; } = 23;

    public GewerkFormat GewerkFormat { get; init; } = GewerkFormat.Numeric;

    /// <summary>Plants are addressed with a sub-plant number (<c>RAR04°01</c>, sheet 27 item 10).</summary>
    public bool Teilanlagen { get; init; } = true;

    public ExtensionVariant ExtensionVariant { get; init; } = ExtensionVariant.Separate;

    /// <summary>Digits of the equipment and function numbers: 2 (AMEV), 1 for the shortened BAS (sheet 27 item 13).</summary>
    public int FunctionNumberDigits { get; init; } = 2;

    /// <summary>BACnet Object_Name holds at least 64 characters (AMEV 2.1).</summary>
    public int MaxTotalLength { get; init; } = 64;

    public const string DefaultKey = "default";

    /// <summary>
    /// The example of AMEV library 1, sheet 4.1: <c>ABF438_04yyzz_R0001</c> = building id (6),
    /// mounting location storey + room (6), information source (5).
    /// </summary>
    public static OperatorSpecification AmevExample(string portfolioKey = DefaultKey) => new()
    {
        PortfolioKey = portfolioKey,
        OrtsBlocks =
        [
            new OrtsBlock { Label = "Gebäude-ID", MaxLength = 6, Source = OrtsSource.BuildingCode },
            new OrtsBlock { Label = "Montageort", MaxLength = 6, Source = OrtsSource.StoreySpace },
            new OrtsBlock { Label = "Informationsquelle", MaxLength = 5, Source = OrtsSource.Free, Default = "R0001" },
        ],
    };
}
