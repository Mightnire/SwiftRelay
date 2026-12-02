using System.Text.Json.Serialization;
using Netch.Utils;

namespace Netch.Models.Modes.ProcessMode;

public class CompositeMode : Redirector
{
    public List<string> SubModes { get; set; } = new();

    [JsonIgnore]
    public bool IsTemporary { get; set; }

    [JsonIgnore]
    public override string TypeText => $"{i18N.Translate("Process")}][{i18N.Translate("Mode Group")}";

    public override string ToString()
    {
        var tempSuffix = IsTemporary ? $" ({i18N.Translate("Temporary")})" : "";
        return $"[1·{TypeText}] {i18NRemark}{tempSuffix}";
    }

    public static CompositeMode FromModes(IEnumerable<Redirector> modes, string remark, bool isTemp = false, Redirector? optionsTemplate = null)
    {
        var composite = new CompositeMode
        {
            IsTemporary = isTemp,
            i18NRemark = remark
        };

        var modeList = modes.ToList();
        foreach (var m in modeList)
        {
            if (!string.IsNullOrEmpty(m.FullName))
            {
                var relPath = Services.ModeService.Instance.GetRelativePath(m.FullName);
                if (!composite.SubModes.Contains(relPath))
                    composite.SubModes.Add(relPath);
            }
        }

        if (optionsTemplate != null)
            CopyOptions(optionsTemplate, composite);

        composite.MergeFrom(modeList);
        return composite;
    }

    public static void CopyOptions(Redirector source, Redirector target)
    {
        target.FilterTCP = source.FilterTCP;
        target.FilterUDP = source.FilterUDP;
        target.FilterICMP = source.FilterICMP;
        target.ICMPDelay = source.ICMPDelay;
        target.FilterDNS = source.FilterDNS;
        target.DNSHost = source.DNSHost;
        target.DNSProxy = source.DNSProxy;
        target.HandleOnlyDNS = source.HandleOnlyDNS;
        target.FilterParent = source.FilterParent;
        target.FilterLoopback = source.FilterLoopback;
        target.FilterIntranet = source.FilterIntranet;
    }

    public void MergeFrom(IEnumerable<Redirector> modes)
    {
        var modeList = modes.ToList();

        // Merge Handle rules
        Handle.Clear();
        foreach (var m in modeList)
        {
            foreach (var h in m.Handle)
            {
                if (!Handle.Contains(h))
                    Handle.Add(h);
            }
        }

        // Merge Bypass rules
        Bypass.Clear();
        foreach (var m in modeList)
        {
            foreach (var b in m.Bypass)
            {
                if (!Bypass.Contains(b))
                    Bypass.Add(b);
            }
        }
    }

    public void ResolveAndMerge()
    {
        var resolvedModes = new List<Redirector>();
        foreach (var sub in SubModes)
        {
            try
            {
                var fullPath = Path.IsPathRooted(sub) ? sub : Services.ModeService.Instance.GetFullPath(sub);
                if (File.Exists(fullPath))
                {
                    var loaded = ModeHelper.LoadMode(fullPath);
                    if (loaded is Redirector red)
                        resolvedModes.Add(red);
                }
                else
                {
                    // Fallback search by filename in loaded modes
                    var fileName = Path.GetFileName(sub);
                    var match = Global.Modes.OfType<Redirector>().FirstOrDefault(m => Path.GetFileName(m.FullName).Equals(fileName, StringComparison.OrdinalIgnoreCase));
                    if (match != null)
                        resolvedModes.Add(match);
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to resolve submode: {Path}", sub);
            }
        }

        if (resolvedModes.Count > 0)
        {
            MergeFrom(resolvedModes);
        }
    }

    public static bool TryRestoreTemporary(
        TemporaryModeData? data,
        IEnumerable<Mode> availableModes,
        out CompositeMode? restored,
        out List<string> missingSubModes)
    {
        restored = null;
        missingSubModes = new List<string>();
        if (data == null || data.SubModes.Count == 0)
            return false;

        var leafModes = availableModes.OfType<Redirector>().Where(m => m is not CompositeMode).ToList();
        var resolvedModes = new List<Redirector>();

        foreach (var sub in data.SubModes)
        {
            var match = FindSubMode(leafModes, sub);
            if (match != null)
            {
                if (!resolvedModes.Contains(match))
                    resolvedModes.Add(match);
            }
            else
            {
                missingSubModes.Add(sub);
            }
        }

        if (resolvedModes.Count == 0)
            return false;

        var remark = string.IsNullOrWhiteSpace(data.Remark)
            ? string.Join(" + ", resolvedModes.Take(2).Select(m => m.i18NRemark))
            : data.Remark;

        restored = FromModes(resolvedModes, remark, isTemp: true);
        data.Options?.ApplyTo(restored);
        return true;
    }

    private static Redirector? FindSubMode(List<Redirector> leafModes, string subPath)
    {
        if (string.IsNullOrWhiteSpace(subPath))
            return null;

        var byRelativeOrSuffix = leafModes.FirstOrDefault(m =>
            !string.IsNullOrEmpty(m.FullName) &&
            (m.FullName.Equals(subPath, StringComparison.OrdinalIgnoreCase) ||
             m.FullName.EndsWith(subPath, StringComparison.OrdinalIgnoreCase)));
        if (byRelativeOrSuffix != null)
            return byRelativeOrSuffix;

        var fileName = Path.GetFileName(subPath);
        if (string.IsNullOrEmpty(fileName))
            return null;

        return leafModes.FirstOrDefault(m =>
            !string.IsNullOrEmpty(m.FullName) &&
            Path.GetFileName(m.FullName).Equals(fileName, StringComparison.OrdinalIgnoreCase));
    }
}

public class TemporaryModeData
{
    public string Remark { get; set; } = string.Empty;

    public List<string> SubModes { get; set; } = new();

    public RedirectorOptions? Options { get; set; }
}

public class RedirectorOptions
{
    public bool? FilterTCP { get; set; }

    public bool? FilterUDP { get; set; }

    public bool? FilterICMP { get; set; }

    public int? ICMPDelay { get; set; }

    public bool? FilterDNS { get; set; }

    public string? DNSHost { get; set; }

    public bool? DNSProxy { get; set; }

    public bool? HandleOnlyDNS { get; set; }

    public bool? FilterParent { get; set; }

    public bool? FilterLoopback { get; set; }

    public bool? FilterIntranet { get; set; }

    public static RedirectorOptions? FromMode(Redirector mode)
    {
        var opts = new RedirectorOptions
        {
            FilterTCP = mode.FilterTCP,
            FilterUDP = mode.FilterUDP,
            FilterICMP = mode.FilterICMP,
            ICMPDelay = mode.ICMPDelay,
            FilterDNS = mode.FilterDNS,
            DNSHost = mode.DNSHost,
            DNSProxy = mode.DNSProxy,
            HandleOnlyDNS = mode.HandleOnlyDNS,
            FilterParent = mode.FilterParent,
            FilterLoopback = mode.FilterLoopback,
            FilterIntranet = mode.FilterIntranet
        };

        return opts.HasAnyOverride() ? opts : null;
    }

    public bool HasAnyOverride()
    {
        return FilterTCP != null ||
               FilterUDP != null ||
               FilterICMP != null ||
               ICMPDelay != null ||
               FilterDNS != null ||
               !string.IsNullOrEmpty(DNSHost) ||
               DNSProxy != null ||
               HandleOnlyDNS != null ||
               FilterParent != null ||
               FilterLoopback != null ||
               FilterIntranet != null;
    }

    public void ApplyTo(Redirector target)
    {
        target.FilterTCP = FilterTCP;
        target.FilterUDP = FilterUDP;
        target.FilterICMP = FilterICMP;
        target.ICMPDelay = ICMPDelay;
        target.FilterDNS = FilterDNS;
        target.DNSHost = DNSHost;
        target.DNSProxy = DNSProxy;
        target.HandleOnlyDNS = HandleOnlyDNS;
        target.FilterParent = FilterParent;
        target.FilterLoopback = FilterLoopback;
        target.FilterIntranet = FilterIntranet;
    }
}
