namespace ISGDoctor.Core.Models;

/// <summary>One labelled line inside a check result (e.g. "C:" -> "331 GB free").</summary>
public sealed record CheckItem(string Label, string Value, CheckStatus Status = CheckStatus.Info);
