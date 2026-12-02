using System.Text;
using System.Text.RegularExpressions;

namespace LocalWebGamePlayer.Core;

internal static partial class HtmlInjector
{
    public const string ScriptTag = "<script src=\"/__lwgp/monitor.js\"></script>";

    /// <summary>HTML의 앞부분에 감시 스크립트를 넣는다. 원본 인코딩은 바꾸지 않는다.</summary>
    public static byte[] Inject(byte[] html)
    {
        // Latin1은 모든 바이트를 그대로 왕복시키므로 UTF-8, EUC-KR 문서가 깨지지 않는다.
        Encoding encoding = html switch
        {
            [0xFF, 0xFE, ..] => Encoding.Unicode,
            [0xFE, 0xFF, ..] => Encoding.BigEndianUnicode,
            _ => Encoding.Latin1,
        };

        var text = encoding.GetString(html);
        return encoding.GetBytes(text.Insert(FindInsertionPoint(text), ScriptTag));
    }

    private static int FindInsertionPoint(string text)
    {
        // 주석 속의 태그는 건너뛴다.
        foreach (Match match in HeadOrCommentPattern().Matches(text))
        {
            if (match.Groups["head"].Success)
            {
                return match.Index + match.Length;
            }
        }

        // <head>가 없으면 doctype 뒤에 넣어 쿼크 모드를 피한다.
        var doctype = DoctypePattern().Match(text);
        if (doctype.Success)
        {
            return doctype.Index + doctype.Length;
        }

        // 문서 맨 앞의 BOM은 그대로 맨 앞에 둔다.
        if (text.StartsWith("ï»¿", StringComparison.Ordinal))
        {
            return 3;
        }

        return text.StartsWith('﻿') ? 1 : 0;
    }

    [GeneratedRegex(@"<!--.*?-->|(?<head><head(?=[\s>/])[^>]*>)", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex HeadOrCommentPattern();

    [GeneratedRegex(@"<!doctype[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex DoctypePattern();
}
