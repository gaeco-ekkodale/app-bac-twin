// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

namespace Gaeco.BacTwin.Domain.Models;

/// <summary>
/// The operator specification (Betreibervorgabe) of one portfolio, stored as JSON
/// (<c>Domain.Bactwin.OperatorSpecification</c>).
/// </summary>
public class OperatorSpecRecord
{
    /// <summary>The <c>ibpdi:Portfolio</c> node id, or "default".</summary>
    public string PortfolioKey { get; set; } = string.Empty;

    public string Json { get; set; } = "{}";

    public string? UpdatedBy { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Audit record of one save or removal: what was decided and sent.</summary>
public class DataPointAudit
{
    public long Id { get; set; }

    public Guid TargetId { get; set; }

    public Guid NodeId { get; set; }

    public Guid? PreviousNodeId { get; set; }

    public string Bas { get; set; } = string.Empty;

    /// <summary>created | updated | replaced | unchanged | removed.</summary>
    public string Status { get; set; } = string.Empty;

    public int EventCount { get; set; }

    public int WarningCount { get; set; }

    public string? Actor { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>One mass import of an AKS list: the data points it created can be removed together.</summary>
public class DataPointImport
{
    public Guid Id { get; set; }

    /// <summary>The use case the import wrote into.</summary>
    public Guid UseCaseId { get; set; }

    public Guid BuildingId { get; set; }

    public string FileName { get; set; } = string.Empty;

    public int RowCount { get; set; }

    public int SavedCount { get; set; }

    public int FailedCount { get; set; }

    public string? Actor { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the import was taken back (its data points removed); null while it stands.</summary>
    public DateTimeOffset? RevokedAt { get; set; }

    public List<DataPointImportItem> Items { get; set; } = [];
}

/// <summary>A data point saved by an import, with its status; only <c>created</c> ones go when the import is taken back.</summary>
public class DataPointImportItem
{
    public long Id { get; set; }

    public Guid ImportId { get; set; }

    public int Row { get; set; }

    public Guid TargetId { get; set; }

    public Guid NodeId { get; set; }

    public string Bas { get; set; } = string.Empty;

    /// <summary>created | updated | replaced | unchanged.</summary>
    public string Status { get; set; } = string.Empty;
}

