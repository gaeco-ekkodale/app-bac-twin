// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Globalization;
using Gaeco.BacTwin.Domain.Import;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Gaeco.BacTwin.Api.Import;

public sealed record XlsxSheet(string Name, IReadOnlyList<string> Headers, IReadOnlyList<SheetRow> Rows);

/// <summary>
/// Reads the first worksheet of an .xlsx: row 1 = headers, every non-empty row below as text cells. An .xlsx is a
/// zip: every part is read up to <see cref="MaxCharactersInPart"/> characters, so a small file cannot unpack into
/// gigabytes of XML (zip bomb).
/// </summary>
public static class XlsxSheetReader
{
    /// <summary>Characters of one part (sheet, shared strings): an AKS list of 5,000 rows needs about 7 million.</summary>
    public const long MaxCharactersInPart = 10_000_000;

    /// <summary>Rows below the header that one import checks and sends as one batch.</summary>
    public const int MaxRows = 5_000;

    public static XlsxSheet Read(Stream stream, int maxRows = MaxRows, long maxCharactersInPart = MaxCharactersInPart)
    {
        using var document = SpreadsheetDocument.Open(stream, false, new OpenSettings { MaxCharactersInPart = maxCharactersInPart });
        var workbook = document.WorkbookPart ?? throw new InvalidDataException("Die Datei enthält keine Arbeitsmappe.");
        var sheet = workbook.Workbook?.Sheets?.Elements<Sheet>().FirstOrDefault()
                    ?? throw new InvalidDataException("Die Arbeitsmappe enthält kein Tabellenblatt.");
        var part = sheet.Id?.Value is { } id && workbook.TryGetPartById(id, out var found) && found is WorksheetPart worksheet
            ? worksheet
            : throw new InvalidDataException("Das erste Tabellenblatt ist kein Arbeitsblatt.");
        var strings = workbook.SharedStringTablePart?.SharedStringTable?.Elements<SharedStringItem>().Select(i => i.InnerText).ToList() ?? [];

        var rows = part.Worksheet?.Descendants<Row>().ToList() ?? [];
        if (rows.Count == 0)
            return new XlsxSheet(sheet.Name?.Value ?? string.Empty, [], []);
        if (rows.Count - 1 > maxRows)
            throw new InvalidDataException($"Die Liste hat {rows.Count - 1} Zeilen, ein Import höchstens {maxRows}: bitte aufteilen.");

        var headers = new Dictionary<int, string>();
        foreach (var cell in rows[0].Elements<Cell>())
            if (Text(cell, strings) is { Length: > 0 } header)
                headers[Column(cell.CellReference?.Value)] = header.Trim();

        var result = new List<SheetRow>();
        foreach (var row in rows.Skip(1))
        {
            var cells = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var cell in row.Elements<Cell>())
                if (headers.TryGetValue(Column(cell.CellReference?.Value), out var header))
                    cells.TryAdd(header, Text(cell, strings));
            if (cells.Values.Any(v => !string.IsNullOrWhiteSpace(v)))
                result.Add(new SheetRow((int)(row.RowIndex?.Value ?? (uint)(result.Count + 2)), cells));
        }

        return new XlsxSheet(sheet.Name?.Value ?? string.Empty, [.. headers.OrderBy(h => h.Key).Select(h => h.Value)], result);
    }

    private static string? Text(Cell cell, List<string> strings)
    {
        if (cell.DataType?.Value == CellValues.InlineString)
            return cell.InlineString?.InnerText;
        var value = cell.CellValue?.Text;
        if (value is null)
            return null;
        if (cell.DataType?.Value == CellValues.SharedString)
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) && index < strings.Count ? strings[index] : null;
        if (cell.DataType?.Value == CellValues.Boolean)
            return value == "1" ? "true" : "false";
        return value;
    }

    /// <summary>Zero-based column of a reference like <c>AB12</c>.</summary>
    private static int Column(string? reference)
    {
        var column = 0;
        foreach (var c in reference ?? string.Empty)
        {
            if (!char.IsLetter(c))
                break;
            column = column * 26 + (char.ToUpperInvariant(c) - 'A' + 1);
        }
        return column - 1;
    }
}
