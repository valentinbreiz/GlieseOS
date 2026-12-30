// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using Cosmos.Kernel.System.Diagnostics;
using GlieseOS.Apps;
using GlieseOS.Network;

namespace GlieseOS.Packages;

/// <summary>
/// An online repository of packages: an address under which <c>repository.json</c> lists the
/// packages, and each is one file to download. The format is the one of Aura's repository: an
/// array of objects whose values are texts.
/// <list type="bullet">
/// <item><c>name</c>, <c>display-name</c>, <c>description</c>, <c>author</c>, <c>version</c>:
/// what the package's manifest says.</item>
/// <item><c>link</c>: the address of the package.</item>
/// <item><c>size</c>: its size in bytes, in digits.</item>
/// <item><c>uses</c>: the interfaces of the system it asks for, with a space between two.</item>
/// </list>
/// A list is not trusted further than a text is: an entry with no name or no link, with a
/// name that is no package's, or with a link that leaves the repository, is left out.
/// </summary>
internal sealed class PackageRepository
{
    /// <summary>The repository the device comes with.</summary>
    public const string DefaultUrl = "https://aura.valentin.bzh/pegasi";

    /// <summary>The largest package the device downloads, in bytes.</summary>
    public const int MaxPackageBytes = 4 * 1024 * 1024;

    private const string ListFile = "repository.json";

    /// <summary>The largest list the device downloads, in bytes.</summary>
    private const int MaxListBytes = 256 * 1024;

    /// <summary>The most packages of a list the device keeps.</summary>
    private const int MaxEntries = 256;

    private readonly INetwork _network;

    /// <summary>The interface the device has nothing to show for, null for none: a package that asks for it is not offered.</summary>
    private readonly string? _missing;

    /// <summary>The repository's address, with no "/" at its end.</summary>
    public string Url { get; }

    /// <param name="url">The repository's address.</param>
    /// <param name="network">What downloads.</param>
    /// <param name="missing">An interface the device has nothing to show for: a watch has no game console.</param>
    public PackageRepository(string url, INetwork network, string? missing = null)
    {
        _missing = missing;
        Url = url.TrimEnd('/');
        _network = network;
    }

    /// <summary>Downloads the repository's list.</summary>
    /// <param name="entries">Takes the packages of the list. Empty unless the answer is <see cref="PackageResult.Done"/>.</param>
    /// <returns>
    /// <see cref="PackageResult.Done"/>, <see cref="PackageResult.NoNetwork"/>,
    /// <see cref="PackageResult.Unreachable"/>, or <see cref="PackageResult.Invalid"/> for
    /// what is not a list.
    /// </returns>
    public PackageResult ReadList(out List<RepositoryEntry> entries)
    {
        entries = [];
        string url = $"{Url}/{ListFile}";
        PackageResult result = ResultOf(_network.Download(url, MaxListBytes, null, out byte[] body));
        if (result != PackageResult.Done)
        {
            return result;
        }

        try
        {
            entries = Parse(body);
            return PackageResult.Done;
        }
        catch (JsonException ex)
        {
            Report($"{url} is not a list of packages: {ex.Message}");
            return PackageResult.Invalid;
        }
    }

    /// <summary>Downloads a package of the list.</summary>
    /// <param name="progress">
    /// Called as the package comes, with the bytes received so far, then the bytes there are
    /// to receive: what the server says, or what the list says when the server does not. Null
    /// when nothing shows it.
    /// </param>
    /// <param name="package">Takes the package's file. Empty unless the answer is <see cref="PackageResult.Done"/>.</param>
    public PackageResult Download(RepositoryEntry entry, Action<int, int>? progress, out byte[] package)
    {
        Action<int, int>? received = progress is null ? null : (bytes, expected) => progress(bytes, expected > 0 ? expected : entry.Size);
        return ResultOf(_network.Download(entry.Link, MaxPackageBytes, received, out package));
    }

    /// <summary>The packages a list tells of, without the entries that are left out.</summary>
    /// <exception cref="JsonException">The text is not JSON, or not an array of objects.</exception>
    private List<RepositoryEntry> Parse(byte[] json)
    {
        ReadOnlyMemory<byte> text = json;
        if (text.Span.StartsWith(Encoding.UTF8.Preamble))
        {
            text = text[Encoding.UTF8.Preamble.Length..];
        }

        List<RepositoryEntry> entries = [];
        using JsonDocument document = JsonDocument.Parse(text);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("it is not an array.");
        }

        foreach (JsonElement element in document.RootElement.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException("one of its entries is not an object.");
            }

            RepositoryEntry? entry = Read(element);
            if (entry is not null && entries.Count < MaxEntries && !Has(entries, entry.Name))
            {
                entries.Add(entry);
            }
        }

        return entries;
    }

    /// <summary>The package an entry of the list tells of, null for an entry that is left out.</summary>
    private RepositoryEntry? Read(JsonElement element)
    {
        string name = Text(element, "name");
        string link = Text(element, "link");
        if (!AppPackage.IsName(name))
        {
            Report($"the list has an entry named '{name}', which is left out");
            return null;
        }

        // A package comes from the repository the list is in, and from nowhere else.
        if (!link.StartsWith($"{Url}/", StringComparison.Ordinal))
        {
            Report($"the list's {name} is at '{link}', outside the repository: it is left out");
            return null;
        }

        string displayName = Text(element, "display-name");
        string[]? uses = element.TryGetProperty("uses", out _) ? Text(element, "uses").Split(' ', StringSplitOptions.RemoveEmptyEntries) : null;
        if (_missing is not null && uses is not null && Array.IndexOf(uses, _missing) >= 0)
        {
            Report($"{name} asks for '{_missing}', which the device does not have: it is left out");
            return null;
        }

        return new RepositoryEntry
        {
            Name = name,
            DisplayName = displayName.Length == 0 ? name : displayName,
            Description = Text(element, "description"),
            Author = Text(element, "author"),
            Version = Text(element, "version"),
            Link = link,
            Size = int.TryParse(Text(element, "size"), out int size) && size > 0 ? size : 0,
            Uses = uses
        };
    }

    /// <summary>The value of a text of an entry. Empty when the entry does not have it, or has something else under that name.</summary>
    private static string Text(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
    }

    private static bool Has(List<RepositoryEntry> entries, string name)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (string.Equals(entries[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static PackageResult ResultOf(DownloadResult result)
    {
        switch (result)
        {
            case DownloadResult.Done:
                return PackageResult.Done;
            case DownloadResult.NoNetwork:
                return PackageResult.NoNetwork;
            case DownloadResult.TooLarge:
                return PackageResult.Invalid;
            default:
                return PackageResult.Unreachable;
        }
    }

    private static void Report(string what)
    {
        Log.WriteString("[GlieseOS] repository: ");
        Log.WriteString(what);
        Log.WriteString("\n");
    }
}
