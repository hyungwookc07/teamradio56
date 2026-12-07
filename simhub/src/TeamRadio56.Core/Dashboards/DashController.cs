using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using TeamRadio56.Core.Diagnostics;
using TeamRadio56.Core.Update;

namespace TeamRadio56.Core.Dashboards
{
    /// <summary>대시보드 탭이 그리는 상태 — 바뀔 때마다 새로 만들어 통째로 갈아 끼운다 (읽는 쪽은 잠그지 않는다).</summary>
    public sealed class DashState
    {
        public DashCatalog Catalog { get; internal set; }
        /// <summary>slug → 상태. 목록을 받은 뒤, 설치한 뒤 다시 잰다.</summary>
        public IReadOnlyDictionary<string, DashStatus> Status { get; internal set; }
            = new Dictionary<string, DashStatus>();
        public bool Busy { get; internal set; }
        /// <summary>설치 중인 대시 (목록 받는 중이면 null).</summary>
        public string BusySlug { get; internal set; }
        public DateTime? CheckedAt { get; internal set; }
        /// <summary>마지막 작업의 실패 — 성공하면 지워진다.</summary>
        public UpdateErrorKind? Error { get; internal set; }
        /// <summary>실패한 설치의 대시 (목록 받기 실패면 null).</summary>
        public string ErrorSlug { get; internal set; }
        /// <summary>방금 설치한 대시 — 화면이 "설치했습니다"를 보이게.</summary>
        public string InstalledSlug { get; internal set; }
        /// <summary>설치 기록이 있고 djson 이 DashTemplates 에 그대로 있는 대시 수 — 목록 없이도 안다 (상태 탭 요약).</summary>
        public int Installed { get; internal set; }

        internal DashState Copy() => (DashState)MemberwiseClone();
    }

    /// <summary>
    /// Dashboards 모듈 — 사이트 목록 받기, 대시 받기·확인·설치, 설치 기록. 화면은 Start* 로 백그라운드에서
    /// 돌리고 Changed 를 받아 State 를 다시 그린다. 셀프테스트는 Refresh/Install 을 바로 부른다.
    /// 다른 모듈을 참조하지 않는다 (Update 의 받기·해시·zip 검사만 쓴다).
    /// </summary>
    public sealed class DashController
    {
        private readonly object _gate = new object();
        private readonly string _templatesDir;
        private readonly string _recordPath;
        private readonly string _workDir;
        private readonly IDownloader _downloader;
        private readonly Uri _catalogUrl;
        private readonly string _pluginVersion;
        private DashState _state = new DashState();

        public event Action Changed;

        /// <param name="templatesDir">SimHub 의 DashTemplates 폴더</param>
        /// <param name="recordPath">설치 기록 파일 (플러그인 폴더의 nightshift_dashboards.txt)</param>
        /// <param name="workDir">받는 동안 둘 폴더 (끝나면 받은 파일을 지운다)</param>
        public DashController(string templatesDir, string recordPath, string workDir, IDownloader downloader,
                              Uri catalogUrl, string pluginVersion)
        {
            _templatesDir = templatesDir;
            _recordPath = recordPath;
            _workDir = workDir;
            _downloader = downloader;
            _catalogUrl = catalogUrl;
            _pluginVersion = pluginVersion;
            _state.Installed = CountInstalled();
        }

        public DashState State => _state;
        public string TemplatesDir => _templatesDir;
        public bool TemplatesDirExists => Directory.Exists(_templatesDir);

        /// <summary>이 대시가 이 플러그인보다 새 버전을 바라는가 (설치는 막지 않는다 — 그 칸만 - 가 된다).</summary>
        public bool NeedsNewerPlugin(DashEntry e) =>
            e != null && e.MinPlugin != null && PluginVersion.Compare(_pluginVersion, e.MinPlugin) < 0;

        public bool StartRefresh() => Start(null, () => Refresh());

        public bool StartInstall(string slug) => Start(slug, () => Install(slug));

        private bool Start(string slug, Action work)
        {
            lock (_gate)
            {
                if (_state.Busy)
                    return false;
                DashState s = _state.Copy();
                s.Busy = true;
                s.BusySlug = slug;
                s.InstalledSlug = null;
                _state = s;
            }
            Raise();
            var t = new Thread(() =>
            {
                try
                {
                    work();
                }
                catch (Exception ex)
                {
                    FileLog.Warn("대시보드 작업 예외: " + ex.Message);
                }
            })
            { IsBackground = true, Name = "nightshift-dashboards" };
            t.Start();
            return true;
        }

        /// <summary>목록을 받아 상태를 잰다. 실패는 State.Error 로 (예외를 던지지 않는다).</summary>
        public void Refresh()
        {
            DashCatalog catalog = null;
            UpdateErrorKind? error = null;
            IReadOnlyDictionary<string, DashStatus> status = null;
            try
            {
                string json = _downloader.DownloadText(_catalogUrl.AbsoluteUri, CancellationToken.None);
                catalog = DashCatalog.Parse(json, _catalogUrl);
                foreach (string why in catalog.Skipped)
                    FileLog.Warn("대시보드 목록에서 뺀 항목 — " + why);
                Dictionary<string, DashRecord> records = DashRecords.Load(_recordPath);
                var folders = new List<string>();
                foreach (DashEntry e in catalog.Entries)
                    folders.Add(e.Folder);
                int removed = DashInstaller.CleanupLeftovers(_templatesDir, folders);
                if (removed > 0)
                    FileLog.Info("지난 대시보드 설치의 임시 파일 " + removed + "개 정리");
                status = Measure(catalog, records);
            }
            catch (Exception ex)
            {
                UpdateException ue = UpdateException.From(ex, "대시보드 목록");
                error = ue.Kind;
                FileLog.Warn("대시보드 목록을 받지 못함: " + ue.Message);
            }
            int installed = CountInstalled();
            Finish(s =>
            {
                if (error == null)
                {
                    s.Catalog = catalog;
                    s.Status = status;
                    s.CheckedAt = DateTime.Now;
                }
                s.Error = error;
                s.ErrorSlug = null;
                s.Installed = installed;
            });
        }

        /// <summary>
        /// 목록의 대시 하나를 받아 확인하고 설치한다. 사용자가 고친 대시(Modified·Foreign)를 덮을지는
        /// 부르는 쪽이 먼저 묻는다. 실패는 State.Error 로.
        /// </summary>
        public void Install(string slug)
        {
            UpdateErrorKind? error = null;
            IReadOnlyDictionary<string, DashStatus> status = null;
            DashCatalog catalog = _state.Catalog;
            DashEntry entry = Find(catalog, slug);
            string file = null;
            try
            {
                if (entry == null)
                    throw new UpdateException(UpdateErrorKind.NotFound, "목록에 없는 대시: " + slug);
                if (!Directory.Exists(_templatesDir))
                    throw new UpdateException(UpdateErrorKind.Io, "DashTemplates 폴더가 없음: " + _templatesDir);
                Directory.CreateDirectory(_workDir);
                file = Path.Combine(_workDir, entry.Folder + ".simhubdash");
                _downloader.DownloadFile(entry.Url.AbsoluteUri, file, null, CancellationToken.None);
                long size = new FileInfo(file).Length;
                if (size != entry.Size)
                    throw new UpdateException(UpdateErrorKind.Integrity,
                        "받은 대시 크기가 목록과 다름: " + size + " ≠ " + entry.Size);
                Sha256Util.Verify(file, entry.Sha256);

                DashInstaller.Result r = DashInstaller.Install(file, _templatesDir, entry.Folder);
                Dictionary<string, DashRecord> records = DashRecords.Load(_recordPath);
                records[entry.Folder] = new DashRecord
                {
                    Folder = entry.Folder,
                    Slug = entry.Slug,
                    ZipSha256 = entry.Sha256,
                    DjsonSha256 = r.DjsonSha256,
                };
                DashRecords.Save(_recordPath, records.Values);
                FileLog.Info("대시보드 설치: " + entry.Name + " → " + Path.Combine(_templatesDir, entry.Folder)
                             + " (파일 " + r.Changed + "/" + r.Total + "개 바뀜)");
                status = Measure(catalog, records);
            }
            catch (Exception ex)
            {
                UpdateException ue = UpdateException.From(ex, "대시보드 설치");
                error = ue.Kind;
                FileLog.Warn("대시보드 설치 실패 (" + slug + "): " + ue.Message);
            }
            finally
            {
                if (file != null)
                {
                    try
                    {
                        if (File.Exists(file))
                            File.Delete(file);
                    }
                    catch (Exception) { }
                }
            }
            int installed = CountInstalled();
            Finish(s =>
            {
                if (status != null)
                    s.Status = status;
                s.Error = error;
                s.ErrorSlug = error == null ? null : slug;
                s.InstalledSlug = error == null ? slug : null;
                s.Installed = installed;
            });
        }

        private IReadOnlyDictionary<string, DashStatus> Measure(DashCatalog catalog, Dictionary<string, DashRecord> records)
        {
            var map = new Dictionary<string, DashStatus>();
            if (catalog == null)
                return map;
            foreach (DashEntry e in catalog.Entries)
            {
                records.TryGetValue(e.Folder, out DashRecord rec);
                // 기록은 폴더로 찾는다. 다른 slug 가 같은 폴더를 쓰던 기록이면 그 대시의 것이 아니다
                if (rec != null && rec.Slug != e.Slug)
                    rec = null;
                map[e.Slug] = DashRecords.StatusOf(e, _templatesDir, rec);
            }
            return map;
        }

        /// <summary>기록이 있고 그 djson 이 아직 있는 대시 수. 기록을 못 읽으면 0.</summary>
        private int CountInstalled()
        {
            try
            {
                int n = 0;
                foreach (DashRecord r in DashRecords.Load(_recordPath).Values)
                    if (File.Exists(DashInstaller.DjsonPath(_templatesDir, r.Folder)))
                        n++;
                return n;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private static DashEntry Find(DashCatalog catalog, string slug)
        {
            if (catalog == null)
                return null;
            foreach (DashEntry e in catalog.Entries)
                if (e.Slug == slug)
                    return e;
            return null;
        }

        private void Finish(Action<DashState> change)
        {
            lock (_gate)
            {
                DashState s = _state.Copy();
                change(s);
                s.Busy = false;
                s.BusySlug = null;
                _state = s;
            }
            Raise();
        }

        private void Raise()
        {
            try
            {
                Changed?.Invoke();
            }
            catch (Exception) { }
        }
    }
}
