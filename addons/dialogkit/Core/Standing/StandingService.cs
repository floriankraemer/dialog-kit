using System;
using System.Collections.Generic;

namespace DialogKit.Core;

/// <summary>
/// Standing operations over an <see cref="IStandingStore"/>. Changes are clamped to <see cref="StandingOptions"/>.
/// Faction changes can spill over to related factions (one level, weighted by the relation).
/// </summary>
public sealed class StandingService : IStandingService
{
    private readonly IStandingStore _store;
    private readonly IStandingPolicy _policy;
    private readonly Func<string, FactionDef?> _factionLookup;
    private readonly StandingOptions _options;
    private readonly IReadOnlyList<StandingTier> _tiers;

    /// <param name="store">Raw standing values.</param>
    /// <param name="policy">Combines personal and faction standing.</param>
    /// <param name="tiers">Bands used by <see cref="GetTier"/>; sorted by MinValue internally.</param>
    /// <param name="factionLookup">Resolves faction ids to definitions (for spillover); null result means no relations.</param>
    /// <param name="options">Value bounds; defaults to unbounded.</param>
    /// <exception cref="ArgumentException">No tiers, or Min greater than Max.</exception>
    public StandingService(
        IStandingStore store,
        IStandingPolicy policy,
        IReadOnlyList<StandingTier> tiers,
        Func<string, FactionDef?> factionLookup,
        StandingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(tiers);
        if (tiers.Count == 0) throw new ArgumentException("At least one standing tier is required.", nameof(tiers));

        _options = options ?? new StandingOptions();
        if (_options.Min > _options.Max) throw new ArgumentException("Min must not exceed Max.", nameof(options));

        _store = store ?? throw new ArgumentNullException(nameof(store));
        _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        _factionLookup = factionLookup ?? throw new ArgumentNullException(nameof(factionLookup));
        _tiers = StandingTiers.Sorted(tiers);
    }

    /// <inheritdoc />
    public IReadOnlyList<StandingTier> Tiers => _tiers;

    /// <summary>The store this service reads and writes; <see cref="DialogSaveState"/> uses it to save standing.</summary>
    public IStandingStore Store => _store;

    /// <inheritdoc />
    public double GetPersonal(string playerId, string characterId) => _store.GetCharacter(playerId, characterId);

    /// <inheritdoc />
    public double GetFaction(string playerId, string factionId) => _store.GetFaction(playerId, factionId);

    /// <inheritdoc />
    public double GetEffective(string playerId, CharacterDef character)
    {
        var personal = _store.GetCharacter(playerId, character.Id);
        double? faction = character.FactionId is null ? null : _store.GetFaction(playerId, character.FactionId);
        return _policy.Effective(personal, faction);
    }

    /// <inheritdoc />
    public StandingTier GetTier(double value) => StandingTiers.Resolve(_tiers, value);

    /// <inheritdoc />
    public void ChangePersonal(string playerId, string characterId, double delta) =>
        _store.SetCharacter(playerId, characterId, Clamp(_store.GetCharacter(playerId, characterId) + delta));

    /// <inheritdoc />
    public void ChangeFaction(string playerId, string factionId, double delta, bool spillover = true)
    {
        ChangeStoredFaction(playerId, factionId, delta);
        if (!spillover) return;

        var faction = _factionLookup(factionId);
        if (faction is null) return;

        foreach (var (relatedId, weight) in faction.Relations)
        {
            if (string.Equals(relatedId, factionId, StringComparison.Ordinal)) continue;
            ChangeStoredFaction(playerId, relatedId, delta * weight);
        }
    }

    private void ChangeStoredFaction(string playerId, string factionId, double delta) =>
        _store.SetFaction(playerId, factionId, Clamp(_store.GetFaction(playerId, factionId) + delta));

    private double Clamp(double value) => Math.Clamp(value, _options.Min, _options.Max);
}
