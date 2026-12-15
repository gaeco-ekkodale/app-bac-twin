// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Security.Cryptography;
using System.Text;

namespace Gaeco.BacTwin.Domain.Bactwin;

/// <summary>
/// The <c>mont:</c> IRIs of a BACtwin data point (ontology/README.md). Property identifiers are the
/// guideline property identifiers, which are also the keys of the node properties in graph events.
/// </summary>
public static class BactwinVocabulary
{
    public const string Namespace = "https://gaeco.ekkodale.com/ontology/mont#";

    public const string DataPoint = Namespace + "BACtwinDataPoint";
    public const string IsAbout = Namespace + "isAbout";

    public const string Bas = Namespace + "bactwinBas";
    public const string OrtsBas = Namespace + "bactwinOrtsBas";
    public const string Gewerk = Namespace + "bactwinGewerk";
    public const string Anlage = Namespace + "bactwinAnlage";
    public const string AnlageNr = Namespace + "bactwinAnlageNr";
    public const string TeilanlageNr = Namespace + "bactwinTeilanlageNr";
    public const string Baugruppe = Namespace + "bactwinBaugruppe";
    public const string BaugruppeNr = Namespace + "bactwinBaugruppeNr";
    public const string Medium = Namespace + "bactwinMedium";
    public const string Position = Namespace + "bactwinPosition";
    public const string Aggregat = Namespace + "bactwinAggregat";
    public const string AggregatNr = Namespace + "bactwinAggregatNr";
    public const string Betriebsmittel = Namespace + "bactwinBetriebsmittel";
    public const string BetriebsmittelNr = Namespace + "bactwinBetriebsmittelNr";
    public const string Funktion = Namespace + "bactwinFunktion";
    public const string FunktionNr = Namespace + "bactwinFunktionNr";
    public const string Erweiterung = Namespace + "bactwinErweiterung";
    public const string ObjectType = Namespace + "bacnetObjectType";
    public const string DeviceInstance = Namespace + "bacnetDeviceInstance";
    public const string ObjectInstance = Namespace + "bacnetObjectInstance";
    public const string ObjectTemplate = Namespace + "bactwinObjectTemplate";
    public const string Description = Namespace + "bactwinDescription";
    public const string Endpoint = Namespace + "bacnetEndpoint";
    public const string Version = Namespace + "bactwinVersion";

    /// <summary>
    /// The display name of the node. Without it the InstanceService names the node after a related
    /// node, i.e. after the room or the door the data point is about (AASX, PBI 9792).
    /// </summary>
    public const string Name = "https://gaeco.ekkodale.com/ontology/mont/BACtwinDataPoint/Name";

    /// <summary>Namespace of the UUIDv5 node ids of BACtwin data points.</summary>
    public static readonly Guid NodeIdNamespace = Guid.Parse("b1c7e2d4-5a6f-5b8c-9d0e-2f3a4b5c6d7e");

    /// <summary>
    /// The graph node id of a data point: UUIDv5 over its complete BAS, which AMEV requires to be
    /// unique in the portfolio. Saving the same data point again therefore hits the same node.
    /// </summary>
    public static Guid NodeId(string bas) => Uuid.V5(NodeIdNamespace, bas);
}

/// <summary>Name-based UUIDs (RFC 9562, version 5).</summary>
public static class Uuid
{
    public static Guid V5(Guid @namespace, string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var namespaceBytes = @namespace.ToByteArray(bigEndian: true);
        var nameBytes = Encoding.UTF8.GetBytes(name);
        var input = new byte[namespaceBytes.Length + nameBytes.Length];
        namespaceBytes.CopyTo(input, 0);
        nameBytes.CopyTo(input, namespaceBytes.Length);

        var hash = SHA1.HashData(input);
        var bytes = hash[..16];
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50); // version 5
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80); // RFC variant
        return new Guid(bytes, bigEndian: true);
    }
}
