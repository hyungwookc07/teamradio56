using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using TeamRadio56.Core.Update;

namespace TeamRadio56.Replay
{
    // 셀프테스트가 같이 쓰는 가짜 구현 — 업데이터(--update-selftest)와 대시보드(--dash-selftest)

    internal sealed class FakeDownloader : IDownloader
    {
        public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
        public readonly List<string> Requests = new List<string>();
        public bool FailAll;
        /// <summary>설정하면 요청이 이 신호를 기다린다 — 작업 중 상태를 붙잡아 두는 용도.</summary>
        public ManualResetEventSlim Gate;

        private byte[] Get(string url, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Gate?.Wait(ct);
            Requests.Add(url);
            if (FailAll)
                throw new UpdateException(UpdateErrorKind.Network, "오프라인 (가짜)");
            if (!Files.TryGetValue(url, out byte[] data))
                throw new UpdateException(UpdateErrorKind.NotFound, "404 (가짜): " + url);
            return data;
        }

        public string DownloadText(string url, CancellationToken ct) => Encoding.UTF8.GetString(Get(url, ct));

        public void DownloadFile(string url, string destPath, Action<long, long> progress, CancellationToken ct)
        {
            byte[] data = Get(url, ct);
            File.WriteAllBytes(destPath + ".part", data);
            progress?.Invoke(data.Length / 2, data.Length);
            progress?.Invoke(data.Length, data.Length);
            if (File.Exists(destPath))
                File.Delete(destPath);
            File.Move(destPath + ".part", destPath);
        }
    }

    /// <summary>잠긴 파일(삭제·이동 불가)과 특정 이동 실패를 흉내 내는 파일 조작.</summary>
    internal sealed class FaultyFileOps : IFileOps
    {
        public readonly HashSet<string> Locked = new HashSet<string>();
        public Func<string, bool> FailMoveTo = _ => false;
        public bool Denied;
        public int Moves;

        public bool Exists(string path) => File.Exists(path);

        public void Move(string src, string dst)
        {
            Moves++;
            if (FailMoveTo(dst))
            {
                if (Denied)
                    throw new UnauthorizedAccessException("가짜 권한 없음: " + dst);
                throw new IOException("가짜 이동 실패: " + dst);
            }
            if (Locked.Contains(src))
                throw new IOException("가짜 잠금: " + src);
            File.Move(src, dst);
        }

        public void Delete(string path)
        {
            if (Locked.Contains(path))
                throw new IOException("가짜 잠금: " + path);
            File.Delete(path);
        }

        public string[] List(string dir) => Directory.GetFiles(dir);
    }
}
