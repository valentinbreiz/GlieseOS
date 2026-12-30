// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Apps.Abi;

/// <summary>A row of a card as an app gives it: the kernel makes the component's row out of it.</summary>
/// <param name="Title">What the row is about.</param>
/// <param name="Value">What it says of it.</param>
/// <param name="Switch">Whether its switch is on, null for a row that has none.</param>
internal readonly record struct AppCardRow(string Title, string Value, bool? Switch);
