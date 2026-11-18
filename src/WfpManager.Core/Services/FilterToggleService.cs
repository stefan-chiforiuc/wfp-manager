using System.Security.Principal;
using WfpManager.Core.Interop;
using WfpManager.Core.Model;
using WfpManager.Core.Naming;
using WfpManager.Core.Storage;

namespace WfpManager.Core.Services;

public sealed record ActivationResult(ulong NewFilterId, bool SecurityRestored, string? SecurityNote);

/// <summary>
/// "Deactivate" = back up the full filter definition, then delete it in a transaction.
/// "Activate" = re-add the filter from that backup with the same GUID key.
/// </summary>
public sealed class FilterToggleService(WfpEngine engine, BackupStore store)
{

    /// <summary>Warnings to show before deactivating a filter.</summary>
    public static List<string> AssessRisk(FilterInfo filter, WfpCatalog catalog)
    {
        var warnings = new List<string>();
        var provider = catalog.Provider(filter.ProviderKey);
        var providerConstant = filter.ProviderKey is { } pk ? KnownGuids.TryGetConstantName(pk) : null;
        if (providerConstant?.StartsWith("FWPM_PROVIDER_MPSSVC", StringComparison.Ordinal) == true
            || string.Equals(provider?.ServiceName, "mpssvc", StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add("This filter belongs to Windows Defender Firewall (MPSSVC). The firewall creates its filters in its own dynamic session, " +
                "so WFP will most likely NOT let this app re-add it later; the firewall re-creates it when its policy is re-applied " +
                "(e.g. disabling/enabling the firewall rule, or a reboot). To change it permanently, change the firewall rule instead.");
        }
        else if (!string.IsNullOrEmpty(provider?.ServiceName))
        {
            warnings.Add($"The owning provider is tied to the service '{provider.ServiceName}', which may re-create this filter when it restarts.");
        }

        if (filter.ProviderContextKey is not null)
        {
            warnings.Add("This filter references a provider context. If that context belongs to another program's dynamic session, " +
                "WFP will refuse to re-add the filter from this app (FWP_E_WRONG_SESSION).");
        }

        if ((filter.Flags & 0x02) != 0)
        {
            warnings.Add("This is a boot-time filter: it is enforced while the system starts, before BFE runs.");
        }

        if ((filter.Flags & 0x01) != 0)
        {
            warnings.Add("This is a persistent filter: deleting it removes it across reboots until you activate it again.");
        }

        if (WfpFormat.IsCallout(filter.ActionType) && !catalog.HasCallout(filter.ActionKey))
        {
            warnings.Add("The callout referenced by this filter is not registered; re-adding it later may fail.");
        }

        if (filter.Action() == "Block")
        {
            warnings.Add("This is a BLOCK filter. Removing it may allow traffic that is currently blocked.");
        }
        else if (filter.Action() == "Permit")
        {
            warnings.Add("This is a PERMIT filter. Removing it may cause traffic to be blocked by other filters.");
        }

        return warnings;
    }

    public DisabledFilterRecord Deactivate(Guid filterKey, WfpCatalog catalog, string? note = null)
    {
        var filter = engine.GetFilter(filterKey)
            ?? throw new InvalidOperationException($"Filter {filterKey:B} no longer exists.");

        ObjectSecurityInfo? security = null;
        try
        {
            security = engine.GetFilterSecurity(filterKey);
        }
        catch (WfpException)
        {
            // Security info is informational; continue without it.
        }

        var record = new DisabledFilterRecord
        {
            Filter = filter,
            DisabledAt = DateTimeOffset.Now,
            DisabledBy = WindowsIdentity.GetCurrent().Name,
            LayerName = catalog.LayerName(filter.LayerKey),
            ProviderName = catalog.ProviderName(filter.ProviderKey),
            OwnerSid = security?.OwnerSid,
            SecuritySddl = security?.Sddl,
            Note = note,
        };

        // Backup first: if it cannot be written, nothing is deleted.
        store.Save(record);
        try
        {
            engine.DeleteFilter(filterKey);
        }
        catch
        {
            store.Delete(filterKey);
            throw;
        }

        return record;
    }

    public ActivationResult Activate(DisabledFilterRecord record)
    {
        ulong id;
        var restored = false;
        string? note = null;
        try
        {
            if (!string.IsNullOrEmpty(record.SecuritySddl))
            {
                try
                {
                    id = engine.AddFilter(record.Filter, record.SecuritySddl);
                    restored = true;
                }
                catch (WfpException ex) when (ex.ErrorCode != WfpException.FWP_E_ALREADY_EXISTS)
                {
                    note = $"Original security descriptor could not be applied ({ex.ErrorName ?? ex.ErrorCode.ToString("X8")}); the filter was added with the default descriptor.";
                    id = engine.AddFilter(record.Filter);
                }
            }
            else
            {
                id = engine.AddFilter(record.Filter);
            }
        }
        catch (WfpException ex) when (ex.ErrorCode == WfpException.FWP_E_ALREADY_EXISTS)
        {
            throw new InvalidOperationException(
                "A filter with this key already exists - it was probably re-created by its owner. The backup was kept.", ex);
        }
        catch (WfpException ex) when (ex.ErrorCode is WfpException.FWP_E_WRONG_SESSION or WfpException.FWP_E_LIFETIME_MISMATCH)
        {
            throw new InvalidOperationException(
                "WFP does not allow this filter to be re-added from another session: it references objects (such as a provider " +
                "context) that live in the owning program's dynamic session. The owner re-creates it when it re-applies its policy " +
                "(for Windows Firewall: disable and re-enable the rule, or reboot). The backup was kept." +
                $"{Environment.NewLine}{Environment.NewLine}Details: {ex.Message}", ex);
        }

        store.Delete(record.Filter.FilterKey);
        return new ActivationResult(id, restored, note);
    }
}

internal static class FilterInfoExtensions
{
    public static string Action(this FilterInfo filter) => WfpFormat.Action(filter.ActionType);
}
