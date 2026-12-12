using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace TeamRadio56.Core.Dashboards
{
    /// <summary>
    /// 자유 칸에 고른 항목 — 설정의 Slots 문자열이자 SimHub 속성 Nightshift.Slots 의 값. 꼴은
    /// "wheel.1=fuel;duo.2=best" (묶음 id.칸 번호=항목 key). 기본값과 같은 칸은 적지 않는다 — 대시는 적힌 것이
    /// 없거나 모르는 항목이면 기본값을 띄운다 (사이트 dashboards/nightshift-wheel/slots.mjs). 이상한 조각은 읽을 때 버린다.
    /// </summary>
    public static class SlotPicks
    {
        private static readonly Regex PartRx = new Regex(@"^([a-z0-9][a-z0-9-]{0,31})\.([1-9][0-9]?)=([a-z0-9]{1,16})$",
                                                         RegexOptions.CultureInvariant);

        /// <summary>읽은 것 — "묶음.번호" → 항목 key, 적힌 순서대로. 같은 칸이 둘이면 뒤의 것.</summary>
        public static List<KeyValuePair<string, string>> Parse(string picks)
        {
            var list = new List<KeyValuePair<string, string>>();
            if (string.IsNullOrEmpty(picks))
                return list;
            foreach (string raw in picks.Split(';'))
            {
                Match m = PartRx.Match(raw.Trim());
                if (!m.Success)
                    continue;
                string slot = m.Groups[1].Value + "." + m.Groups[2].Value;
                list.RemoveAll(p => p.Key == slot);
                list.Add(new KeyValuePair<string, string>(slot, m.Groups[3].Value));
            }
            return list;
        }

        /// <summary>칸에 고른 항목 key — 고른 것이 없으면 null (기본값).</summary>
        public static string Get(string picks, string group, int number)
        {
            string slot = group + "." + number;
            foreach (KeyValuePair<string, string> p in Parse(picks))
                if (p.Key == slot)
                    return p.Value;
            return null;
        }

        /// <summary>칸 하나를 바꾼 문자열 — key 가 null 이면 그 칸을 지운다(기본값으로). 이상한 조각은 버린다.</summary>
        public static string Set(string picks, string group, int number, string key)
        {
            string slot = group + "." + number;
            List<KeyValuePair<string, string>> list = Parse(picks);
            list.RemoveAll(p => p.Key == slot);
            if (key != null)
            {
                if (!PartRx.IsMatch(slot + "=" + key))
                    throw new ArgumentException("칸·항목 이름 이상: " + slot + "=" + key);
                list.Add(new KeyValuePair<string, string>(slot, key));
            }
            var sb = new StringBuilder();
            foreach (KeyValuePair<string, string> p in list)
            {
                if (sb.Length > 0)
                    sb.Append(';');
                sb.Append(p.Key).Append('=').Append(p.Value);
            }
            return sb.ToString();
        }
    }
}
