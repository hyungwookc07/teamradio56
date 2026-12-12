using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using TeamRadio56.Core.Update;

namespace TeamRadio56.Core.Dashboards
{
    /// <summary>대시의 그림 (사이트 meta.json 의 screenshot, PNG) — 카드에 보인다. 해시로 확인하고 캐시한다.</summary>
    public sealed class DashShot
    {
        /// <summary>목록과 같은 호스트의 절대 주소.</summary>
        public Uri Url { get; internal set; }
        public string Sha256 { get; internal set; }
        public long Size { get; internal set; }
    }

    /// <summary>사이트 목록의 대시 하나 — 검사를 통과한 것만 만들어진다.</summary>
    public sealed class DashEntry
    {
        public string Slug { get; internal set; }
        public string Name { get; internal set; }
        public string SummaryKo { get; internal set; }
        public string SummaryEn { get; internal set; }
        /// <summary>받을 .simhubdash — 목록과 같은 호스트의 절대 주소.</summary>
        public Uri Url { get; internal set; }
        public Uri PageKo { get; internal set; }
        public Uri PageEn { get; internal set; }
        /// <summary>DashTemplates 안의 폴더 이름 (= zip 의 맨 위 폴더).</summary>
        public string Folder { get; internal set; }
        public string Sha256 { get; internal set; }
        public long Size { get; internal set; }
        /// <summary>필요한 최소 플러그인 버전 x.y.z — Nightshift.* 속성을 쓰는 대시만. 없으면 null.</summary>
        public string MinPlugin { get; internal set; }
        /// <summary>시리즈 이름 (소문자 한 낱말) — Nightshift 시리즈는 "nightshift". 없거나 이상하면 null (그 밖의 대시).</summary>
        public string Series { get; internal set; }

        /// <summary>카드의 그림 — 없거나 이상하면 null (항목은 그대로 쓴다).</summary>
        public DashShot Shot { get; internal set; }

        /// <summary>같은 배치의 MOZA 판 — 목록의 MOZA 항목과 서로를 가리킬 때만. 없으면 null.</summary>
        public MozaEntry Moza { get; internal set; }

        /// <summary>목록이 적은 짝의 slug — 짝을 맞출 때만 쓴다.</summary>
        internal string PairSlug { get; set; }

        /// <summary>
        /// 같은 배치의 기기별 판 (목록의 variants) — 카드에서 기기를 골라 그 판을 설치하거나(SimHub) 파일로 받는다(MOZA).
        /// 이 항목 자신이 기본 판으로 그 안에 있다. 판이 없거나 목록의 판이 쓸 수 없으면 빈 목록 (예전처럼 항목 하나).
        /// </summary>
        public IReadOnlyList<DashVariant> Variants { get; internal set; } = new DashVariant[0];

        /// <summary>기기별 판이면 그 판들을 묶은 항목 (카드), 아니면 null.</summary>
        public DashEntry Parent { get; internal set; }

        /// <summary>판의 id — 기기별 판의 SimHub 항목만 (기본 판도). 아니면 null.</summary>
        public string VariantId { get; internal set; }

        internal DashCatalog.VariantDto[] VariantDtos { get; set; }

        /// <summary>이 대시의 자유 칸 — 없으면 null. 기기별 판은 판마다 다를 수 있다 (판의 SimHub 항목을 본다).</summary>
        public SlotGroup Slots { get; internal set; }

        internal string SlotsId { get; set; }

        /// <summary>
        /// 자유 칸의 자리 (칸 1부터, 그림 위에 칸을 그려 누르게) — 목록의 slot_rects. 없거나 칸 수와 안 맞으면 null
        /// (화면은 칸 이름 버튼으로 대신한다).
        /// </summary>
        public IReadOnlyList<SlotRect> SlotRects { get; internal set; }

        internal double[][] SlotRectsDto { get; set; }

        /// <summary>Nightshift 시리즈인가 — 대시보드 탭이 다른 대시와 따로 묶는다.</summary>
        public bool IsNightshift => Series == DashCatalog.SeriesNightshift;

        public string Summary(string lang) => lang == "en" ? SummaryEn : SummaryKo;
        public Uri Page(string lang) => lang == "en" ? PageEn : PageKo;
    }

    /// <summary>
    /// 기기별 판 하나 — 기기 이름(화면 크기·장비)과 해상도, 그리고 SimHub 판이면 설치할 항목(Simhub), MOZA 판이면 받을
    /// 항목(Moza). SimHub 판의 항목은 slug 가 "&lt;카드 slug&gt;@&lt;id&gt;" 이고 DashTemplates 폴더가 따로다
    /// (기본 판은 카드 항목 그대로). 그래서 설치·업데이트·상태는 예전 항목과 똑같이 돈다.
    /// </summary>
    public sealed class DashVariant
    {
        public string Id { get; internal set; }
        public string DeviceKo { get; internal set; }
        public string DeviceEn { get; internal set; }
        public int Width { get; internal set; }
        public int Height { get; internal set; }
        public bool IsDefault { get; internal set; }
        public DashEntry Simhub { get; internal set; }
        public MozaEntry Moza { get; internal set; }

        public string Device(string lang) => lang == "en" ? DeviceEn : DeviceKo;
        public DashShot Shot => Simhub != null ? Simhub.Shot : Moza?.Shot;
    }

    /// <summary>
    /// 사이트 목록의 MOZA Pit House 대시 하나 (.mzdash) — 플러그인은 설치하지 않는다. 확인해서 사용자가 고른
    /// 곳에 파일로 저장해 주면, 사용자가 Pit House 에서 가져온다.
    /// </summary>
    public sealed class MozaEntry
    {
        public string Slug { get; internal set; }
        public string Name { get; internal set; }
        public string SummaryKo { get; internal set; }
        public string SummaryEn { get; internal set; }
        /// <summary>받을 파일 — 목록과 같은 호스트의 절대 주소.</summary>
        public Uri Url { get; internal set; }
        public Uri PageKo { get; internal set; }
        public Uri PageEn { get; internal set; }
        /// <summary>저장할 때 처음 보이는 파일 이름 (폴더 없는 이름, .mzdash 또는 .zip).</summary>
        public string FileName { get; internal set; }
        public string Sha256 { get; internal set; }
        public long Size { get; internal set; }
        public string Series { get; internal set; }
        /// <summary>카드의 그림 — 없거나 이상하면 null.</summary>
        public DashShot Shot { get; internal set; }
        /// <summary>같은 배치의 SimHub 판 — 서로를 가리킬 때만. 없으면 null.</summary>
        public DashEntry Simhub { get; internal set; }

        internal string PairSlug { get; set; }

        /// <summary>SimHub LED 프로파일(.ledsprofile)인가 — 목록의 leds 칸. 받아 저장만 하고, 사용자가 SimHub 에서 가져온다.</summary>
        public bool IsLeds { get; internal set; }

        public bool IsNightshift => Series == DashCatalog.SeriesNightshift;

        public string Summary(string lang) => lang == "en" ? SummaryEn : SummaryKo;
        public Uri Page(string lang) => lang == "en" ? PageEn : PageKo;
    }

    /// <summary>자유 칸에 고를 수 있는 항목 하나 (사이트 data/slots.json 의 items).</summary>
    public sealed class SlotItem
    {
        public string Key { get; internal set; }
        public string NameKo { get; internal set; }
        public string NameEn { get; internal set; }
        public string Name(string lang) => lang == "en" ? NameEn : NameKo;
    }

    /// <summary>자유 칸 하나 — 이름, 기본 항목, 고를 수 있는 항목(순서대로).</summary>
    public sealed class SlotDef
    {
        /// <summary>1부터.</summary>
        public int Number { get; internal set; }
        public string NameKo { get; internal set; }
        public string NameEn { get; internal set; }
        public SlotItem Default { get; internal set; }
        public IReadOnlyList<SlotItem> Items { get; internal set; }
        public string Name(string lang) => lang == "en" ? NameEn : NameKo;
    }

    /// <summary>자유 칸 하나의 자리 — 대시 크기에 대한 비율 (0~1), 왼쪽 위 기준.</summary>
    public struct SlotRect
    {
        public double X, Y, W, H;
    }

    /// <summary>
    /// 대시 하나의 자유 칸 묶음 (data/slots.json 의 groups) — 고른 항목은 Nightshift.Slots 속성에
    /// "id.번호=항목" 으로 실려 대시가 읽는다 (<see cref="SlotPicks"/>).
    /// </summary>
    public sealed class SlotGroup
    {
        public string Id { get; internal set; }
        public IReadOnlyList<SlotDef> Slots { get; internal set; }
    }

    /// <summary>
    /// 사이트가 빌드 때 내는 대시보드 목록 (simrut site/scripts/catalog.mjs, /dashboards/catalog.json).
    /// 규칙: 형식은 넓히기만 한다 — 모르는 필드는 무시하고, 형식 번호가 1이 아니면(깨진 변경은 새 파일로
    /// 나온다) 읽지 않는다. 항목 하나가 이상하면 그 항목만 빼고(Skipped에 이유), 나머지는 쓴다.
    /// 파일 주소는 목록과 같은 scheme·호스트·포트만 — 목록이 다른 곳의 파일을 받게 하지 못한다.
    /// dashboards 는 SimHub 대시만, MOZA 대시는 따로 moza 에 있다 (그 칸을 모르는 옛 플러그인이 MOZA 파일을
    /// 설치하려 들지 않게). 같은 배치의 두 판은 SimHub 항목의 moza, MOZA 항목의 simhub 이 서로를 가리킨다.
    /// 두 목록 모두 shot·shot_sha256·shot_size 로 카드의 그림을 싣는다 (없을 수 있다).
    /// </summary>
    public sealed class DashCatalog
    {
        public const int Format = 1;
        public const string DefaultUrl = "https://simracing-utils.pages.dev/dashboards/catalog.json";
        /// <summary>대시 파일 하나의 상한 — 글꼴·썸네일을 넣어도 몇 MB다. 넘으면 그 항목을 뺀다.</summary>
        public const long MaxDashBytes = 64L * 1024 * 1024;
        /// <summary>그림 하나의 상한 — 사이트 빌드가 이보다 큰 그림을 막는다 (catalog.mjs 의 SHOT_MAX).</summary>
        public const long ShotMax = 2L * 1024 * 1024;
        /// <summary>Nightshift 시리즈의 series 값 (사이트 meta.json 의 "series").</summary>
        public const string SeriesNightshift = "nightshift";

        private static readonly Regex SlugRx = new Regex(@"^[a-z0-9][a-z0-9-]{0,63}$", RegexOptions.CultureInvariant);
        private static readonly Regex FolderRx = new Regex(@"^[A-Za-z0-9][A-Za-z0-9 _.-]{0,99}$", RegexOptions.CultureInvariant);
        private static readonly Regex VersionRx = new Regex(@"^\d+\.\d+\.\d+$", RegexOptions.CultureInvariant);
        private static readonly Regex VariantIdRx = new Regex(@"^[a-z0-9][a-z0-9-]{0,31}$", RegexOptions.CultureInvariant);
        private static readonly Regex SlotKeyRx = new Regex(@"^[a-z0-9]{1,16}$", RegexOptions.CultureInvariant);
        private static readonly Regex SeriesRx = new Regex(@"^[a-z0-9][a-z0-9-]{0,31}$", RegexOptions.CultureInvariant);
        private static readonly Regex FileRx = new Regex(@"^[A-Za-z0-9][A-Za-z0-9 _.()-]{0,99}\.(mzdash|zip)$",
                                                         RegexOptions.CultureInvariant);
        private static readonly Regex LedsFileRx = new Regex(@"^[A-Za-z0-9][A-Za-z0-9 _.()-]{0,99}\.ledsprofile$",
                                                             RegexOptions.CultureInvariant);
        private static readonly string[] Reserved =
        {
            "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };

        /// <summary>카드가 되는 항목 — 목록의 dashboards 순서.</summary>
        public IReadOnlyList<DashEntry> Entries { get; }
        /// <summary>
        /// 설치할 수 있는 SimHub 항목 전부 — Entries 와 기기별 판의 항목(기본 판이 아닌 것). 상태·설치·정리는 이것으로.
        /// </summary>
        public IReadOnlyList<DashEntry> AllEntries { get; }
        /// <summary>MOZA 대시 — 받아서 파일로 저장만 한다.</summary>
        public IReadOnlyList<MozaEntry> Moza { get; }
        /// <summary>SimHub LED 프로파일 — MOZA 대시처럼 받아서 파일로 저장만 한다 (IsLeds).</summary>
        public IReadOnlyList<MozaEntry> Leds { get; }
        /// <summary>뺀 항목과 이유 — 로그용.</summary>
        public IReadOnlyList<string> Skipped { get; }
        /// <summary>자유 칸 묶음 (id → 묶음). 목록에 없으면 비어 있다.</summary>
        public IReadOnlyDictionary<string, SlotGroup> SlotGroups { get; private set; } = new Dictionary<string, SlotGroup>();

        private DashCatalog(List<DashEntry> entries, List<DashEntry> all, List<MozaEntry> moza, List<MozaEntry> leds,
                            List<string> skipped)
        {
            Entries = entries;
            AllEntries = all;
            Moza = moza;
            Leds = leds;
            Skipped = skipped;
        }

        /// <summary>
        /// DashTemplates 폴더 이름으로 쓸 수 있는가 — 영숫자로 시작, 영숫자·공백·_ . - 만, 점·공백으로 끝나지
        /// 않고, Windows 예약 이름이 아님. 점으로 시작하지 않으므로 설치 중 임시 이름(.nightshift…)과 겹치지 않는다.
        /// </summary>
        public static bool IsSafeFolder(string folder)
        {
            if (folder == null || !FolderRx.IsMatch(folder) || folder.EndsWith(".") || folder.EndsWith(" "))
                return false;
            string stem = folder.Split('.')[0].Trim();
            foreach (string r in Reserved)
                if (string.Equals(stem, r, StringComparison.OrdinalIgnoreCase))
                    return false;
            return true;
        }

        /// <summary>
        /// MOZA 대시를 저장할 이름으로 쓸 수 있는가 — 폴더 없는 이름, 영숫자로 시작, 영숫자·공백·_ . ( ) - 만,
        /// .mzdash 또는 .zip 으로 끝나고, Windows 예약 이름이 아님.
        /// </summary>
        public static bool IsSafeFileName(string name) => IsSafeFileName(name, FileRx);

        /// <summary>LED 프로파일을 저장할 이름 — IsSafeFileName 과 같되 .ledsprofile 로 끝난다.</summary>
        public static bool IsSafeLedsFileName(string name) => IsSafeFileName(name, LedsFileRx);

        private static bool IsSafeFileName(string name, Regex rx)
        {
            if (name == null || !rx.IsMatch(name))
                return false;
            string stem = name.Split('.')[0].Trim();
            foreach (string r in Reserved)
                if (string.Equals(stem, r, StringComparison.OrdinalIgnoreCase))
                    return false;
            return true;
        }

        /// <summary>목록 JSON 을 읽는다. 형식 자체가 틀리면 UpdateException(BadManifest/UnsupportedFormat).</summary>
        public static DashCatalog Parse(string json, Uri catalogUrl)
        {
            if (catalogUrl == null || !catalogUrl.IsAbsoluteUri)
                throw new ArgumentException("목록 주소는 절대 주소여야 함", nameof(catalogUrl));
            CatalogDto dto;
            try
            {
                // 직렬화기(와 그 JSON 리더)는 끝이 잘린 JSON 도 읽어 버린다 — 받다 끊긴 목록을 쓰지 않게
                if (!IsComplete(json))
                    throw new SerializationException("JSON 이 끝나지 않음 (괄호가 닫히지 않음)");
                // UTF-8 BOM 은 받은 글자 맨 앞에 \uFEFF 로 남는다 — 직렬화기는 그것을 읽지 못한다
                byte[] bytes = Encoding.UTF8.GetBytes(json.TrimStart('\uFEFF'));
                var ser = new DataContractJsonSerializer(typeof(CatalogDto));
                using (var ms = new MemoryStream(bytes))
                    dto = (CatalogDto)ser.ReadObject(ms);
            }
            catch (Exception ex) when (ex is SerializationException || ex is InvalidCastException
                                       || ex is ArgumentException || ex is FormatException)
            {
                throw new UpdateException(UpdateErrorKind.BadManifest, "대시보드 목록을 읽을 수 없음", ex);
            }
            if (dto == null)
                throw new UpdateException(UpdateErrorKind.BadManifest, "대시보드 목록이 비었음");
            if (dto.Format != Format)
                throw new UpdateException(UpdateErrorKind.UnsupportedFormat,
                    "대시보드 목록 형식 " + dto.Format + " — 이 플러그인은 " + Format + " 만 읽는다");

            var entries = new List<DashEntry>();
            var skipped = new List<string>();
            var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (EntryDto e in dto.Dashboards ?? new EntryDto[0])
            {
                string why = Check(e, catalogUrl, out DashEntry entry);
                if (why == null && !folders.Add(entry.Folder))
                    why = "폴더가 앞 항목과 겹침";
                if (why != null)
                    skipped.Add((e != null && e.Slug != null ? e.Slug : "?") + ": " + why);
                else
                    entries.Add(entry);
            }

            // slug 는 사이트 전체에서 하나 — 화면이 slug 로 진행·결과를 찾으므로 겹치는 MOZA 항목은 뺀다
            var slugs = new HashSet<string>(StringComparer.Ordinal);
            foreach (DashEntry e in entries)
                slugs.Add(e.Slug);
            var moza = new List<MozaEntry>();
            foreach (MozaDto m in dto.Moza ?? new MozaDto[0])
            {
                string why = CheckMoza(m, catalogUrl, out MozaEntry entry);
                if (why == null && !slugs.Add(entry.Slug))
                    why = "slug 가 앞 항목과 겹침";
                if (why != null)
                    skipped.Add("moza " + (m != null && m.Slug != null ? m.Slug : "?") + ": " + why);
                else
                    moza.Add(entry);
            }
            var leds = new List<MozaEntry>();
            foreach (MozaDto m in dto.Leds ?? new MozaDto[0])
            {
                string why = CheckMoza(m, catalogUrl, out MozaEntry entry, true);
                if (why == null && !slugs.Add(entry.Slug))
                    why = "slug 가 앞 항목과 겹침";
                if (why != null)
                    skipped.Add("leds " + (m != null && m.Slug != null ? m.Slug : "?") + ": " + why);
                else
                    leds.Add(entry);
            }

            // 짝은 둘이 서로를 가리킬 때만 — 한쪽만 적었으면 둘 다 짝 없이 보인다
            foreach (DashEntry e in entries)
            {
                if (e.PairSlug == null)
                    continue;
                foreach (MozaEntry m in moza)
                    if (m.Slug == e.PairSlug && m.PairSlug == e.Slug && m.Simhub == null)
                    {
                        e.Moza = m;
                        m.Simhub = e;
                        break;
                    }
            }
            // 기기별 판 — 판 하나가 이상하면 그 판만 빼고, 기본 판이 없거나 남은 판이 둘보다 적으면 판 없이 (예전 카드)
            var all = new List<DashEntry>(entries);
            foreach (DashEntry e in entries)
            {
                if (e.VariantDtos == null)
                    continue;
                List<DashVariant> vs = CheckVariants(e, catalogUrl, moza, folders, skipped);
                if (vs != null)
                {
                    e.Variants = vs;
                    foreach (DashVariant v in vs)
                        if (v.Simhub != null && !v.IsDefault)
                            all.Add(v.Simhub);
                }
                e.VariantDtos = null;
            }
            // 자유 칸 — 묶음이 이상하면 그 묶음만 빼고, 모르는 묶음을 적은 대시는 자유 칸 없이 (대시는 기본값을 띄운다)
            Dictionary<string, SlotGroup> groups = CheckSlots(dto.Slots, skipped);
            foreach (DashEntry e in all)
            {
                if (e.SlotsId == null)
                    continue;
                if (groups.TryGetValue(e.SlotsId, out SlotGroup g))
                {
                    e.Slots = g;
                    e.SlotRects = CheckRects(e.SlotRectsDto, g.Slots.Count);
                }
                else
                    skipped.Add(e.Slug + ": 자유 칸 묶음 " + e.SlotsId + " 이 목록에 없음");
                e.SlotsId = null;
                e.SlotRectsDto = null;
            }
            return new DashCatalog(entries, all, moza, leds, skipped) { SlotGroups = groups };
        }

        /// <summary>항목 e 의 기기별 판. 쓸 수 없으면 null. 쓴 폴더는 folders 에 더한다.</summary>
        private static List<DashVariant> CheckVariants(DashEntry e, Uri catalogUrl, List<MozaEntry> moza,
                                                       HashSet<string> folders, List<string> skipped)
        {
            var list = new List<DashVariant>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var mine = new List<string>();
            bool hasDefault = false;
            foreach (VariantDto v in e.VariantDtos)
            {
                string why = null;
                DashVariant dv = null;
                if (v == null || v.Id == null || !VariantIdRx.IsMatch(v.Id))
                    why = "id 이상";
                else if (!ids.Add(v.Id))
                    why = "id 가 겹침";
                else if (v.Width < 100 || v.Width > 8000 || v.Height < 100 || v.Height > 8000)
                    why = "해상도 이상";
                else if (string.IsNullOrWhiteSpace(v.Device?.Ko) && string.IsNullOrWhiteSpace(v.Device?.En))
                    why = "기기 이름 없음";
                else
                {
                    dv = new DashVariant
                    {
                        Id = v.Id,
                        DeviceKo = (v.Device.Ko ?? v.Device.En).Trim(),
                        DeviceEn = (v.Device.En ?? v.Device.Ko).Trim(),
                        Width = v.Width,
                        Height = v.Height,
                    };
                    if (v.Format == "moza")
                    {
                        foreach (MozaEntry m in moza)
                            if (m.Slug == v.Slug)
                                dv.Moza = m;
                        // 목록의 MOZA 항목과 같은 파일이어야 한다 — 다른 곳의 파일을 받게 하지 않는다
                        if (dv.Moza == null)
                            why = "MOZA 판이 목록에 없음";
                        else if (!string.Equals(v.Sha256, dv.Moza.Sha256, StringComparison.OrdinalIgnoreCase))
                            why = "MOZA 판의 sha256 이 목록과 다름";
                    }
                    else if (v.Format == "simhub" && v.Default)
                    {
                        // 기본 판은 이 항목 자신이다
                        if (hasDefault)
                            why = "기본 판이 둘";
                        else if (!string.Equals(v.Folder, e.Folder, StringComparison.OrdinalIgnoreCase)
                                 || !string.Equals(v.Sha256, e.Sha256, StringComparison.OrdinalIgnoreCase))
                            why = "기본 판이 항목과 다름";
                        else
                        {
                            hasDefault = true;
                            dv.IsDefault = true;
                            dv.Simhub = e;
                        }
                    }
                    else if (v.Format == "simhub")
                    {
                        var dto = new EntryDto
                        {
                            Slug = e.Slug,
                            Name = e.Name,
                            Url = v.Url,
                            Folder = v.Folder,
                            Sha256 = v.Sha256,
                            Size = v.Size,
                            MinPlugin = e.MinPlugin,
                            Shot = v.Shot,
                            ShotSha256 = v.ShotSha256,
                            ShotSize = v.ShotSize,
                            Slots = v.Slots,
                            SlotRects = v.SlotRects,
                        };
                        why = Check(dto, catalogUrl, out DashEntry ve);
                        if (why == null && (folders.Contains(v.Folder) || mine.Contains(v.Folder, StringComparer.OrdinalIgnoreCase)))
                            why = "폴더가 다른 항목과 겹침";
                        if (why == null)
                        {
                            ve.Slug = e.Slug + "@" + v.Id;
                            ve.SummaryKo = e.SummaryKo;
                            ve.SummaryEn = e.SummaryEn;
                            ve.PageKo = e.PageKo;
                            ve.PageEn = e.PageEn;
                            ve.Series = e.Series;
                            ve.Parent = e;
                            ve.VariantId = v.Id;
                            dv.Simhub = ve;
                            mine.Add(v.Folder);
                        }
                    }
                    else
                        why = "형식 이상";
                }
                if (why != null)
                    skipped.Add(e.Slug + " 판 " + (v?.Id ?? "?") + ": " + why);
                else
                    list.Add(dv);
            }
            if (!hasDefault || list.Count < 2)
            {
                skipped.Add(e.Slug + ": 기기별 판을 쓰지 않음 (" + (hasDefault ? "판이 하나뿐" : "기본 판 없음") + ")");
                return null;
            }
            foreach (string f in mine)
                folders.Add(f);
            foreach (DashVariant v in list)
                if (v.IsDefault)
                    e.VariantId = v.Id;
            return list;
        }

        /// <summary>목록의 slots — 쓸 수 있는 묶음만. 항목 하나가 이상하면 그 항목만 뺀다.</summary>
        private static Dictionary<string, SlotGroup> CheckSlots(SlotsDto dto, List<string> skipped)
        {
            var groups = new Dictionary<string, SlotGroup>(StringComparer.Ordinal);
            if (dto == null)
                return groups;
            var items = new Dictionary<string, SlotItem>(StringComparer.Ordinal);
            foreach (SlotItemDto i in dto.Items ?? new SlotItemDto[0])
            {
                if (i == null || i.Key == null || !SlotKeyRx.IsMatch(i.Key) || items.ContainsKey(i.Key))
                {
                    skipped.Add("slots 항목 " + (i?.Key ?? "?") + ": key 이상");
                    continue;
                }
                string ko = string.IsNullOrWhiteSpace(i.Name?.Ko) ? i.Key : i.Name.Ko.Trim();
                string en = string.IsNullOrWhiteSpace(i.Name?.En) ? ko : i.Name.En.Trim();
                items[i.Key] = new SlotItem { Key = i.Key, NameKo = ko, NameEn = en };
            }
            foreach (SlotGroupDto g in dto.Groups ?? new SlotGroupDto[0])
            {
                string why = null;
                var slots = new List<SlotDef>();
                if (g == null || g.Id == null || !SeriesRx.IsMatch(g.Id))
                    why = "id 이상";
                else if (groups.ContainsKey(g.Id))
                    why = "id 가 겹침";
                else if (g.Slots == null || g.Slots.Length == 0 || g.Slots.Length > 16)
                    why = "칸 수 이상";
                else
                {
                    List<SlotItem> all = Known(g.Items, items);
                    for (int n = 0; n < g.Slots.Length && why == null; n++)
                    {
                        SlotDefDto d = g.Slots[n];
                        List<SlotItem> list = d?.Items != null ? Known(d.Items, items) : all;
                        SlotItem def = null;
                        foreach (SlotItem it in list)
                            if (it.Key == d?.Default)
                                def = it;
                        if (def == null)
                            why = "칸 " + (n + 1) + " 의 기본 항목 이상";
                        else
                        {
                            string ko = string.IsNullOrWhiteSpace(d.Name?.Ko) ? (n + 1).ToString() : d.Name.Ko.Trim();
                            string en = string.IsNullOrWhiteSpace(d.Name?.En) ? ko : d.Name.En.Trim();
                            slots.Add(new SlotDef { Number = n + 1, NameKo = ko, NameEn = en, Default = def, Items = list });
                        }
                    }
                }
                if (why != null)
                    skipped.Add("slots 묶음 " + (g?.Id ?? "?") + ": " + why);
                else
                    groups[g.Id] = new SlotGroup { Id = g.Id, Slots = slots };
            }
            return groups;
        }

        /// <summary>칸 자리 — 칸 수만큼, 0~1 안, 넓이가 있는 것만. 아니면 null.</summary>
        private static IReadOnlyList<SlotRect> CheckRects(double[][] rects, int count)
        {
            if (rects == null || rects.Length != count)
                return null;
            var list = new List<SlotRect>();
            foreach (double[] r in rects)
            {
                if (r == null || r.Length != 4)
                    return null;
                foreach (double v in r)
                    if (double.IsNaN(v) || v < 0 || v > 1)
                        return null;
                if (r[2] <= 0 || r[3] <= 0 || r[0] + r[2] > 1.0001 || r[1] + r[3] > 1.0001)
                    return null;
                list.Add(new SlotRect { X = r[0], Y = r[1], W = r[2], H = r[3] });
            }
            return list;
        }

        /// <summary>keys 중 목록에 있는 항목만, 순서대로, 겹치지 않게.</summary>
        private static List<SlotItem> Known(string[] keys, Dictionary<string, SlotItem> items)
        {
            var list = new List<SlotItem>();
            foreach (string k in keys ?? new string[0])
                if (k != null && items.TryGetValue(k, out SlotItem it) && !list.Contains(it))
                    list.Add(it);
            return list;
        }

        /// <summary>
        /// 객체 하나로 된 JSON 이 끝까지 왔는가 — 문자열 밖의 괄호가 맞고, 맨 바깥 객체가 닫힌 뒤엔 공백뿐.
        /// 형식 전체를 검사하지는 않는다 (그건 직렬화기가 한다).
        /// </summary>
        internal static bool IsComplete(string json)
        {
            if (json == null)
                return false;
            int depth = 0;
            bool inString = false, escape = false, started = false, closed = false;
            foreach (char c in json)
            {
                if (closed)
                {
                    if (!char.IsWhiteSpace(c))
                        return false;
                    continue;
                }
                if (inString)
                {
                    if (escape)
                        escape = false;
                    else if (c == '\\')
                        escape = true;
                    else if (c == '"')
                        inString = false;
                    continue;
                }
                if (c == '"')
                    inString = true;
                else if (c == '{' || c == '[')
                {
                    if (!started && c != '{')
                        return false;
                    started = true;
                    depth++;
                }
                else if (c == '}' || c == ']')
                {
                    if (--depth < 0)
                        return false;
                    if (depth == 0)
                        closed = true;
                }
                else if (!started && !char.IsWhiteSpace(c) && c != '\uFEFF')
                    return false;
            }
            return closed;
        }

        private static string Check(EntryDto e, Uri catalogUrl, out DashEntry entry)
        {
            entry = null;
            if (e == null)
                return "빈 항목";
            if (e.Slug == null || !SlugRx.IsMatch(e.Slug))
                return "slug 이상";
            if (string.IsNullOrWhiteSpace(e.Name))
                return "이름 없음";
            if (!IsSafeFolder(e.Folder))
                return "폴더 이름을 쓸 수 없음";
            if (!Sha256Util.IsHex64(e.Sha256))
                return "sha256 이상";
            if (e.Size <= 0 || e.Size > MaxDashBytes)
                return "크기 이상";
            if (e.MinPlugin != null && !VersionRx.IsMatch(e.MinPlugin))
                return "min_plugin 이상";
            Uri url = SameHost(catalogUrl, e.Url);
            if (url == null)
                return "파일 주소가 목록과 다른 곳";
            entry = new DashEntry
            {
                Slug = e.Slug,
                Name = e.Name.Trim(),
                SummaryKo = e.Summary?.Ko ?? "",
                SummaryEn = e.Summary?.En ?? e.Summary?.Ko ?? "",
                Url = url,
                PageKo = SameHost(catalogUrl, e.Page?.Ko),
                PageEn = SameHost(catalogUrl, e.Page?.En) ?? SameHost(catalogUrl, e.Page?.Ko),
                Folder = e.Folder,
                Sha256 = e.Sha256.ToLowerInvariant(),
                Size = e.Size,
                MinPlugin = e.MinPlugin,
                // 시리즈는 묶어 보이는 데만 쓴다 — 이상하면 항목을 빼지 않고 시리즈 없음으로
                Series = e.Series != null && SeriesRx.IsMatch(e.Series) ? e.Series : null,
                Shot = CheckShot(catalogUrl, e.Shot, e.ShotSha256, e.ShotSize),
                PairSlug = e.Moza,
                VariantDtos = e.Variants,
                SlotsId = e.Slots,
                SlotRectsDto = e.SlotRects,
            };
            return null;
        }

        private static string CheckMoza(MozaDto m, Uri catalogUrl, out MozaEntry entry, bool leds = false)
        {
            entry = null;
            if (m == null)
                return "빈 항목";
            if (m.Slug == null || !SlugRx.IsMatch(m.Slug))
                return "slug 이상";
            if (string.IsNullOrWhiteSpace(m.Name))
                return "이름 없음";
            if (leds ? !IsSafeLedsFileName(m.File) : !IsSafeFileName(m.File))
                return "파일 이름을 쓸 수 없음";
            if (!Sha256Util.IsHex64(m.Sha256))
                return "sha256 이상";
            if (m.Size <= 0 || m.Size > MaxDashBytes)
                return "크기 이상";
            Uri url = SameHost(catalogUrl, m.Url);
            if (url == null)
                return "파일 주소가 목록과 다른 곳";
            entry = new MozaEntry
            {
                Slug = m.Slug,
                Name = m.Name.Trim(),
                SummaryKo = m.Summary?.Ko ?? "",
                SummaryEn = m.Summary?.En ?? m.Summary?.Ko ?? "",
                Url = url,
                PageKo = SameHost(catalogUrl, m.Page?.Ko),
                PageEn = SameHost(catalogUrl, m.Page?.En) ?? SameHost(catalogUrl, m.Page?.Ko),
                FileName = m.File,
                Sha256 = m.Sha256.ToLowerInvariant(),
                Size = m.Size,
                Series = m.Series != null && SeriesRx.IsMatch(m.Series) ? m.Series : null,
                Shot = CheckShot(catalogUrl, m.Shot, m.ShotSha256, m.ShotSize),
                PairSlug = leds ? null : m.Simhub,
                IsLeds = leds,
            };
            return null;
        }

        /// <summary>
        /// 그림은 보이는 데만 쓴다 — 주소가 다른 곳이거나 해시·크기가 이상하면 항목을 빼지 않고 그림 없음(null)으로.
        /// </summary>
        private static DashShot CheckShot(Uri catalogUrl, string url, string sha256, long size)
        {
            Uri abs = SameHost(catalogUrl, url);
            if (abs == null || !Sha256Util.IsHex64(sha256) || size <= 0 || size > ShotMax)
                return null;
            return new DashShot { Url = abs, Sha256 = sha256.ToLowerInvariant(), Size = size };
        }

        /// <summary>목록 주소 기준으로 푼 절대 주소 — scheme·호스트·포트가 같을 때만, 아니면 null.</summary>
        private static Uri SameHost(Uri baseUrl, string relative)
        {
            if (string.IsNullOrEmpty(relative) || !Uri.TryCreate(baseUrl, relative, out Uri abs))
                return null;
            if (!string.Equals(abs.Scheme, baseUrl.Scheme, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(abs.Host, baseUrl.Host, StringComparison.OrdinalIgnoreCase)
                || abs.Port != baseUrl.Port)
                return null;
            return abs;
        }

        [DataContract]
        private sealed class CatalogDto
        {
            [DataMember(Name = "format")] public int Format { get; set; }
            [DataMember(Name = "dashboards")] public EntryDto[] Dashboards { get; set; }
            [DataMember(Name = "moza")] public MozaDto[] Moza { get; set; }
            [DataMember(Name = "leds")] public MozaDto[] Leds { get; set; }
            [DataMember(Name = "slots")] public SlotsDto Slots { get; set; }
        }

        [DataContract]
        private sealed class SlotsDto
        {
            [DataMember(Name = "items")] public SlotItemDto[] Items { get; set; }
            [DataMember(Name = "groups")] public SlotGroupDto[] Groups { get; set; }
        }

        [DataContract]
        private sealed class SlotItemDto
        {
            [DataMember(Name = "key")] public string Key { get; set; }
            [DataMember(Name = "name")] public PairDto Name { get; set; }
        }

        [DataContract]
        private sealed class SlotGroupDto
        {
            [DataMember(Name = "id")] public string Id { get; set; }
            [DataMember(Name = "slots")] public SlotDefDto[] Slots { get; set; }
            [DataMember(Name = "items")] public string[] Items { get; set; }
        }

        [DataContract]
        private sealed class SlotDefDto
        {
            [DataMember(Name = "name")] public PairDto Name { get; set; }
            [DataMember(Name = "default")] public string Default { get; set; }
            [DataMember(Name = "items")] public string[] Items { get; set; }
        }

        [DataContract]
        private sealed class EntryDto
        {
            [DataMember(Name = "slug")] public string Slug { get; set; }
            [DataMember(Name = "name")] public string Name { get; set; }
            [DataMember(Name = "summary")] public PairDto Summary { get; set; }
            [DataMember(Name = "url")] public string Url { get; set; }
            [DataMember(Name = "page")] public PairDto Page { get; set; }
            [DataMember(Name = "folder")] public string Folder { get; set; }
            [DataMember(Name = "sha256")] public string Sha256 { get; set; }
            [DataMember(Name = "size")] public long Size { get; set; }
            [DataMember(Name = "min_plugin")] public string MinPlugin { get; set; }
            [DataMember(Name = "series")] public string Series { get; set; }
            [DataMember(Name = "moza")] public string Moza { get; set; }
            [DataMember(Name = "shot")] public string Shot { get; set; }
            [DataMember(Name = "shot_sha256")] public string ShotSha256 { get; set; }
            [DataMember(Name = "shot_size")] public long ShotSize { get; set; }
            [DataMember(Name = "variants")] public VariantDto[] Variants { get; set; }
            [DataMember(Name = "slots")] public string Slots { get; set; }
            [DataMember(Name = "slot_rects")] public double[][] SlotRects { get; set; }
        }

        [DataContract]
        internal sealed class VariantDto
        {
            [DataMember(Name = "id")] public string Id { get; set; }
            [DataMember(Name = "device")] public PairDto Device { get; set; }
            [DataMember(Name = "format")] public string Format { get; set; }
            [DataMember(Name = "width")] public int Width { get; set; }
            [DataMember(Name = "height")] public int Height { get; set; }
            [DataMember(Name = "url")] public string Url { get; set; }
            [DataMember(Name = "folder")] public string Folder { get; set; }
            [DataMember(Name = "file")] public string File { get; set; }
            [DataMember(Name = "slug")] public string Slug { get; set; }
            [DataMember(Name = "sha256")] public string Sha256 { get; set; }
            [DataMember(Name = "size")] public long Size { get; set; }
            [DataMember(Name = "default")] public bool Default { get; set; }
            [DataMember(Name = "shot")] public string Shot { get; set; }
            [DataMember(Name = "shot_sha256")] public string ShotSha256 { get; set; }
            [DataMember(Name = "shot_size")] public long ShotSize { get; set; }
            [DataMember(Name = "slots")] public string Slots { get; set; }
            [DataMember(Name = "slot_rects")] public double[][] SlotRects { get; set; }
        }

        [DataContract]
        private sealed class MozaDto
        {
            [DataMember(Name = "slug")] public string Slug { get; set; }
            [DataMember(Name = "name")] public string Name { get; set; }
            [DataMember(Name = "summary")] public PairDto Summary { get; set; }
            [DataMember(Name = "url")] public string Url { get; set; }
            [DataMember(Name = "page")] public PairDto Page { get; set; }
            [DataMember(Name = "file")] public string File { get; set; }
            [DataMember(Name = "sha256")] public string Sha256 { get; set; }
            [DataMember(Name = "size")] public long Size { get; set; }
            [DataMember(Name = "series")] public string Series { get; set; }
            [DataMember(Name = "simhub")] public string Simhub { get; set; }
            [DataMember(Name = "shot")] public string Shot { get; set; }
            [DataMember(Name = "shot_sha256")] public string ShotSha256 { get; set; }
            [DataMember(Name = "shot_size")] public long ShotSize { get; set; }
        }

        [DataContract]
        internal sealed class PairDto
        {
            [DataMember(Name = "ko")] public string Ko { get; set; }
            [DataMember(Name = "en")] public string En { get; set; }
        }
    }
}
