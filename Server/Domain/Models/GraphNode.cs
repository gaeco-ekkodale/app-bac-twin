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

/// <summary>An active node of the use case graph, read from the graph projection.</summary>
public class GraphNode
{
    public Guid Id { get; set; }

    /// <summary>The guideline class identifier, e.g. <c>.../ifc/4.3/class/IfcDoor</c>.</summary>
    public string ClassificationIdentifier { get; set; } = string.Empty;

    /// <summary>Derived from the property whose identifier ends in <c>/Name</c> (as the InstanceService names nodes).</summary>
    public string? Name { get; set; }

    /// <summary>Derived from the property whose identifier ends in <c>/GlobalId</c>.</summary>
    public string? IfcGlobalId { get; set; }

    /// <summary>The values that are set, keyed by the guideline property identifier.</summary>
    public Dictionary<string, string> Properties { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>A relation of the use case graph whose ends both exist and are active: subject -propertyUri-> object.</summary>
public class GraphEdge
{
    public Guid SubjectId { get; set; }

    public string PropertyUri { get; set; } = string.Empty;

    public Guid ObjectId { get; set; }
}
