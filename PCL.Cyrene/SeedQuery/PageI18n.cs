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

    private static readonly Lazy<string> DictJson = new(LoadDict, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>词条数量，写日志用。</summary>
    public static int Count { get; } = ReadCount();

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
        var assembly = typeof(PageI18n).Assembly;
        using var stream = assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException("找不到汉化词条资源：" + ResourceName);
        using var reader = new StreamReader(stream, Encoding.UTF8, true);
        return reader.ReadToEnd().Trim();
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
