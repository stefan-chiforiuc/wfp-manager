using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.NetworkManagement.WindowsFilteringPlatform;
using WfpManager.Core.Model;

namespace WfpManager.Core.Interop;

/// <summary>Maps native FWPM_* structures to the managed model and builds native filters from it.</summary>
internal static unsafe class ObjectMapper
{
    internal const uint FilterFlagHasProviderContext = (uint)FWPM_FILTER_FLAGS.FWPM_FILTER_FLAG_HAS_PROVIDER_CONTEXT;
    internal const uint FilterFlagDisabled = (uint)FWPM_FILTER_FLAGS.FWPM_FILTER_FLAG_DISABLED;

    private static string? Str(PWSTR p) => p.Value == null ? null : new string(p.Value);

    private static Guid? OptGuid(Guid* p) => p == null ? null : *p;

    public static FilterInfo ToFilter(FWPM_FILTER0* f)
    {
        var flags = (uint)f->flags;
        var hasContext = (flags & FilterFlagHasProviderContext) != 0;
        var conditions = new List<ConditionInfo>((int)f->numFilterConditions);
        for (var i = 0; i < f->numFilterConditions; i++)
        {
            var c = &f->filterCondition[i];
            conditions.Add(new ConditionInfo
            {
                FieldKey = c->fieldKey,
                MatchType = (uint)c->matchType,
                Value = ValueMarshaller.Read(&c->conditionValue),
            });
        }

        return new FilterInfo
        {
            FilterKey = f->filterKey,
            FilterId = f->filterId,
            Name = Str(f->displayData.name) ?? string.Empty,
            Description = Str(f->displayData.description),
            Flags = flags,
            ProviderKey = OptGuid(f->providerKey),
            ProviderData = ValueMarshaller.BlobToBase64(f->providerData),
            LayerKey = f->layerKey,
            SubLayerKey = f->subLayerKey,
            Weight = ValueMarshaller.Read(&f->weight),
            EffectiveWeight = ValueMarshaller.Read(&f->effectiveWeight),
            Conditions = conditions,
            ActionType = (uint)f->action.type,
            ActionKey = f->action.filterType,
            RawContext = hasContext ? 0 : f->rawContext,
            ProviderContextKey = hasContext ? f->providerContextKey : null,
        };
    }

    public static LayerInfo ToLayer(FWPM_LAYER0* l)
    {
        var fields = new List<LayerFieldInfo>((int)l->numFields);
        for (var i = 0; i < l->numFields; i++)
        {
            var fld = &l->field[i];
            fields.Add(new LayerFieldInfo(fld->fieldKey == null ? Guid.Empty : *fld->fieldKey, (uint)fld->type, (WfpDataType)fld->dataType));
        }

        return new LayerInfo
        {
            LayerKey = l->layerKey,
            LayerId = l->layerId,
            Name = Str(l->displayData.name) ?? string.Empty,
            Description = Str(l->displayData.description),
            Flags = l->flags,
            DefaultSubLayerKey = l->defaultSubLayerKey,
            Fields = fields,
        };
    }

    public static SubLayerInfo ToSubLayer(FWPM_SUBLAYER0* s) => new()
    {
        SubLayerKey = s->subLayerKey,
        Name = Str(s->displayData.name) ?? string.Empty,
        Description = Str(s->displayData.description),
        Flags = s->flags,
        ProviderKey = OptGuid(s->providerKey),
        ProviderData = ValueMarshaller.BlobToBase64(s->providerData),
        Weight = s->weight,
    };

    public static ProviderInfo ToProvider(FWPM_PROVIDER0* p) => new()
    {
        ProviderKey = p->providerKey,
        Name = Str(p->displayData.name) ?? string.Empty,
        Description = Str(p->displayData.description),
        Flags = p->flags,
        ServiceName = Str(p->serviceName),
        ProviderData = ValueMarshaller.BlobToBase64(p->providerData),
    };

    public static CalloutInfo ToCallout(FWPM_CALLOUT0* c) => new()
    {
        CalloutKey = c->calloutKey,
        CalloutId = c->calloutId,
        Name = Str(c->displayData.name) ?? string.Empty,
        Description = Str(c->displayData.description),
        Flags = c->flags,
        ProviderKey = OptGuid(c->providerKey),
        ProviderData = ValueMarshaller.BlobToBase64(c->providerData),
        ApplicableLayer = c->applicableLayer,
    };

    public static ProviderContextInfo ToProviderContext(FWPM_PROVIDER_CONTEXT3* c) => new()
    {
        ProviderContextKey = c->providerContextKey,
        ProviderContextId = c->providerContextId,
        Name = Str(c->displayData.name) ?? string.Empty,
        Description = Str(c->displayData.description),
        Flags = c->flags,
        ProviderKey = OptGuid(c->providerKey),
        ProviderData = ValueMarshaller.BlobToBase64(c->providerData),
        ContextType = (uint)c->type,
    };

    /// <summary>
    /// Builds a native FWPM_FILTER0 (allocated in <paramref name="arena"/>) suitable for FwpmFilterAdd0.
    /// Runtime-only fields (filterId, effectiveWeight) and the BFE-managed DISABLED flag are not copied.
    /// </summary>
    public static FWPM_FILTER0* ToNativeFilter(FilterInfo filter, NativeArena arena)
    {
        var n = arena.Alloc<FWPM_FILTER0>();
        n->filterKey = filter.FilterKey;
        n->displayData.name = new PWSTR(arena.String(filter.Name));
        n->displayData.description = new PWSTR(arena.String(filter.Description));
        n->flags = (FWPM_FILTER_FLAGS)(filter.Flags & ~FilterFlagDisabled);
        n->providerKey = filter.ProviderKey is { } pk ? arena.Guid(pk) : null;
        n->providerData = ValueMarshaller.BlobValue(filter.ProviderData, arena);
        n->layerKey = filter.LayerKey;
        n->subLayerKey = filter.SubLayerKey;
        ValueMarshaller.Write(filter.Weight, &n->weight, arena);

        n->numFilterConditions = (uint)filter.Conditions.Count;
        if (filter.Conditions.Count > 0)
        {
            n->filterCondition = arena.Alloc<FWPM_FILTER_CONDITION0>(filter.Conditions.Count);
            for (var i = 0; i < filter.Conditions.Count; i++)
            {
                var src = filter.Conditions[i];
                var dst = &n->filterCondition[i];
                dst->fieldKey = src.FieldKey;
                dst->matchType = (FWP_MATCH_TYPE)src.MatchType;
                ValueMarshaller.Write(src.Value, &dst->conditionValue, arena);
            }
        }

        n->action.type = (FWP_ACTION_TYPE)filter.ActionType;
        n->action.filterType = filter.ActionKey;

        if ((filter.Flags & FilterFlagHasProviderContext) != 0 && filter.ProviderContextKey is { } ctx)
        {
            n->providerContextKey = ctx;
        }
        else
        {
            n->rawContext = filter.RawContext;
        }

        return n;
    }

    public static bool IsCalloutAction(uint actionType) => (actionType & PInvoke.FWP_ACTION_FLAG_CALLOUT) != 0;
}
