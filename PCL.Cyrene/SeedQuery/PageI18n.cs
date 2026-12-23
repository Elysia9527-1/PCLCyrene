using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace PCL.Cyrene;

/// <summary>
/// Chunkbase 页面汉化的词条表。
/// 词条在 SeedQuery\\page-i18n.json（内嵌资源），改翻译只动那份 JSON，不用碰代码逻辑。
/// 匹配规则：按文本节点 trim 后整段相等替换；大小写敏感；同一个英文写两种变体就都列一条。
/// </summary>
internal static class PageI18n
{
    private const string ResourceName = "PCL.Cyrene.SeedQuery.page-i18n.json";

    // 注意：下面 Source / Diag 必须写在 DictJson / Count 之前。
    // 静态字段初始化按书写顺序执行，Count 的初始化会触发 LoadDict，
    // 如果把带初始值的 Source 写在后面，会把 LoadDict 设好的值又改回默认。
    /// <summary>这份词条是从哪来的：external（PCL\seed-i18n.json）还是 embedded（exe 内嵌）。</summary>
    public static string Source { get; private set; } = "embedded";

    /// <summary>外部词条加载诊断，写日志定位用。</summary>
    public static string Diag { get; private set; } = "";

    private static readonly Lazy<string> DictJson = new(LoadDict, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>词条数量，写日志用。</summary>
    public static int Count { get; } = ReadCount();

    /// <summary>外部覆盖文件：和 exe 同级的 PCL\seed-i18n.json，改了重启就生效，不用重编译。</summary>
    public static string ExternalFile =>
        Path.Combine(AppContext.BaseDirectory, "PCL", "seed-i18n.json");

    /// <summary>整段注入脚本：词条表 + 遍历替换 + 新弹层监听。</summary>
    public static string BuildScript() => "(function(){\n  var dict = " + DictJson.Value + ";\n" + Runtime + "\n})();";

    private static int ReadCount()
    {
        try
        {
            return System.Text.Json.JsonDocument.Parse(DictJson.Value).RootElement.EnumerateObject().Count();
        }
        catch
        {
            return 0;
        }
    }

    private static string LoadDict()
    {
        var external = TryLoadExternal();
        if (external != null)
        {
            Source = "external";
            return external;
        }

        var assembly = typeof(PageI18n).Assembly;
        using var stream = assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException("找不到汉化词条资源：" + ResourceName);
        using var reader = new StreamReader(stream, Encoding.UTF8, true);
        return reader.ReadToEnd().Trim();
    }

    /// <summary>读外部覆盖文件；不在、读不了、不是合法 JSON 对象，都返回 null 交回内嵌那份。</summary>
    private static string? TryLoadExternal()
    {
        try
        {
            var file = ExternalFile;
            if (!File.Exists(file))
            {
                Diag = "miss:" + file;
                return null;
            }
            var text = File.ReadAllText(file, Encoding.UTF8).Trim();
            if (text.Length < 2 || text[0] != '{')
            {
                Diag = "notjson";
                return null;
            }
            using var doc = System.Text.Json.JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object) return null;
            if (doc.RootElement.EnumerateObject().Count() == 0) return null;
            Diag = "ok";
            return text;
        }
        catch (Exception ex)
        {
            // 写错了就静默回落，别让启动器因为一份词条打不开
            Diag = "err:" + ex.GetType().Name + ":" + ex.Message;
            return null;
        }
    }

    private const string Runtime = """
      window.__cclDict = dict;

      window.__cclTranslate = function(root){
        if (!root) return 0;
        var walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT, null);
        var n, hits = 0, guard = 0;
        while ((n = walker.nextNode()) && guard++ < 20000) {
          var raw = n.nodeValue;
          if (!raw) continue;
          var trimmed = raw.trim();
          if (!trimmed) continue;
          var hit = dict[trimmed];
          if (hit && raw !== hit) { n.nodeValue = hit; hits++; }
        }
        var fields = root.querySelectorAll ? root.querySelectorAll('[placeholder],[title],[aria-label]') : [];
        for (var i = 0; i < fields.length; i++) {
          var attrs = ['placeholder', 'title', 'aria-label'];
          for (var a = 0; a < attrs.length; a++) {
            var v = fields[i].getAttribute(attrs[a]);
            if (!v) continue;
            var t = v.trim();
            var h = dict[t];
            if (h && v !== h) fields[i].setAttribute(attrs[a], h);
          }
        }
        return hits;
      };

      window.__cclTranslate(document.body);

      if (!window.__cclI18nObs) {
        var pending = null;
        window.__cclI18nObs = new MutationObserver(function(){
          if (pending) return;
          pending = setTimeout(function(){ pending = null; window.__cclTranslate(document.body); }, 150);
        });
        window.__cclI18nObs.observe(document.body, { childList: true, subtree: true, characterData: true });
      }
      return true;
    """;
}
