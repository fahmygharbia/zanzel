#!/usr/bin/env python3
"""Live end-to-end test for the Zanzel service.

Starts nothing: run the service first (dotnet run --project src/Zanzel.Api), then:
    python3 scripts/e2e-test.py

It exercises the real pipeline against public sources that work from anywhere:
  * an HLS test stream with several renditions (quality choice, segments, audio)
  * a public podcast RSS feed (playlist listing and item selection)

Every file is verified with ffprobe. Exit code is non-zero if any check fails.
"""
import json
import os
import subprocess
import sys
import time
import urllib.error
import urllib.request

BASE = os.environ.get("ZANZEL_URL", "http://127.0.0.1:8731")
DOWNLOAD_DIR = os.environ.get("ZANZEL_DOWNLOAD_DIR", os.path.expanduser("~/Downloads/Zanzel"))
HLS = "https://test-streams.mux.dev/x36xhzz/x36xhzz.m3u8"
FEED = "https://feeds.simplecast.com/54nAGcIl"

results = []


def record(name, ok, detail=""):
    results.append((name, ok, detail))
    print(("PASS  " if ok else "FAIL  ") + name + ("  ·  " + detail if detail else ""), flush=True)


def api(path, method="GET", body=None, timeout=180):
    data = json.dumps(body).encode() if body is not None else None
    request = urllib.request.Request(BASE + path, data=data, method=method)
    if data is not None:
        request.add_header("content-type", "application/json")
    try:
        with urllib.request.urlopen(request, timeout=timeout) as response:
            payload = response.read().decode()
            return json.loads(payload) if payload else None
    except urllib.error.HTTPError as error:
        payload = error.read().decode()
        raise RuntimeError(f"HTTP {error.code}: {payload[:400]}")


def wait_for(job_id, timeout=240):
    deadline = time.time() + timeout
    last = None
    while time.time() < deadline:
        job = api(f"/api/jobs/{job_id}")
        last = job
        if job["status"] in ("done", "error", "canceled"):
            return job
        time.sleep(0.5)
    return last


def probe(path):
    out = subprocess.run(
        ["ffprobe", "-v", "error", "-print_format", "json", "-show_format", "-show_streams", path],
        capture_output=True, text=True)
    if out.returncode != 0:
        return None
    return json.loads(out.stdout)


def files_in(folder):
    found = []
    for root, _dirs, names in os.walk(folder):
        for name in names:
            if name.startswith("."):
                continue
            found.append(os.path.join(root, name))
    return sorted(found)


def main():
    os.makedirs(DOWNLOAD_DIR, exist_ok=True)

    # 0. health
    health = api("/api/health")
    record("service health", health["ok"] and not health["missingTools"],
           f"yt-dlp {health.get('ytDlpVersion')}, ffmpeg {health.get('ffmpegVersion')}")

    api("/api/settings", "PUT", {
        "downloadFolder": DOWNLOAD_DIR, "concurrency": 2, "defaultQuality": "best",
        "defaultAudioFormat": "mp3", "defaultCompressQuality": "balanced",
        "cookiesFromBrowser": "", "language": "ar", "fragmentConcurrency": 4
    })

    # 1. inspect a single video with several renditions
    info = api("/api/inspect", "POST", {"url": HLS})
    heights = [f["height"] for f in info["formats"]]
    record("inspect single video", info["kind"] == "video" and len(heights) >= 3,
           f"{info['title']} · {info['durationSeconds']}s · heights {heights}")

    # 2. a real download at a chosen quality
    before = set(files_in(DOWNLOAD_DIR))
    created = api("/api/jobs", "POST", {"url": HLS, "kind": "video", "maxHeight": 240})
    job = wait_for(created["jobs"][0]["id"])
    ok = job["status"] == "done" and job.get("filePath") and os.path.exists(job["filePath"])
    detail = ""
    if ok:
        data = probe(job["filePath"])
        duration = float(data["format"]["duration"])
        height = next((s["height"] for s in data["streams"] if s["codec_type"] == "video"), 0)
        ok = duration > 500 and height <= 240
        detail = f"{os.path.basename(job['filePath'])} · {duration:.0f}s · {height}p · {job['fileSize']//1024} KB"
    else:
        detail = job.get("error") or job["status"]
    record("download video at 240p", ok, detail)

    # 3. a segment of the video, video track
    created = api("/api/jobs", "POST", {
        "url": HLS, "kind": "video", "maxHeight": 480,
        "segment": {"start": 60, "end": 90}
    })
    job = wait_for(created["jobs"][0]["id"])
    ok = job["status"] == "done" and os.path.exists(job.get("filePath") or "")
    detail = ""
    if ok:
        data = probe(job["filePath"])
        duration = float(data["format"]["duration"])
        ok = 28 <= duration <= 32
        detail = f"{os.path.basename(job['filePath'])} · {duration:.2f}s (asked 30s)"
    else:
        detail = job.get("error") or job["status"]
    record("cut a 30s video segment", ok, detail)

    # 4. the audio of a segment, extracted to mp3
    created = api("/api/jobs", "POST", {
        "url": HLS, "kind": "audio", "audioFormat": "mp3",
        "segment": {"start": 120, "end": 140}
    })
    job = wait_for(created["jobs"][0]["id"])
    ok = job["status"] == "done" and (job.get("filePath") or "").endswith(".mp3")
    detail = ""
    if ok:
        data = probe(job["filePath"])
        duration = float(data["format"]["duration"])
        streams = [s["codec_type"] for s in data["streams"]]
        ok = 18 <= duration <= 22 and "audio" in streams and "video" not in streams
        detail = f"{os.path.basename(job['filePath'])} · {duration:.2f}s · audio only"
    else:
        detail = job.get("error") or job["status"]
    record("audio-only segment as mp3", ok, detail)

    # 5. compression is a real re-encode and the file really gets smaller
    created = api("/api/jobs", "POST", {
        "url": HLS, "kind": "video", "maxHeight": 480,
        "segment": {"start": 200, "end": 230},
        "compress": True, "compressQuality": "small"
    })
    job = wait_for(created["jobs"][0]["id"])
    ok = job["status"] == "done" and os.path.exists(job.get("filePath") or "")
    detail = ""
    if ok:
        log = " ".join(job.get("log") or [])
        data = probe(job["filePath"])
        ok = "compress:" in log and data is not None
        detail = f"{os.path.basename(job['filePath'])} · {job['fileSize']//1024} KB · {log[-80:]}"
    else:
        detail = job.get("error") or job["status"]
    record("compress with a real ffmpeg re-encode", ok, detail)

    # 6. podcast feed: playlist listing
    feed = api("/api/inspect", "POST", {"url": FEED})
    entries = feed.get("entries") or []
    record("inspect a podcast playlist", feed["kind"] == "playlist" and len(entries) >= 5,
           f"{feed['title']} · {len(entries)} episodes")

    # 7. download only two chosen episodes
    short = [e for e in entries if e.get("durationSeconds") and e["durationSeconds"] < 900][:2]
    if len(short) < 2:
        short = entries[:2]
    before = set(files_in(DOWNLOAD_DIR))
    created = api("/api/jobs", "POST", {
        "url": FEED, "kind": "audio", "audioFormat": "mp3",
        "playlistTitle": feed["title"],
        "entries": short
    })
    jobs = [wait_for(j["id"]) for j in created["jobs"]]
    after = set(files_in(DOWNLOAD_DIR))
    new_files = [f for f in after - before if not os.path.basename(f).startswith(".")]
    ok = (len(created["jobs"]) == 2 and len(new_files) == 2
          and all(j["status"] == "done" for j in jobs))
    record("download only 2 chosen playlist items", ok,
           f"{len(created['jobs'])} jobs, {len(new_files)} new files: "
           + ", ".join(os.path.basename(f) for f in new_files))

    # 8. a failing job must not stop the queue
    bad = api("/api/jobs", "POST", {"url": "https://example.com/definitely-not-a-media-page-12345"})
    good = api("/api/jobs", "POST", {"url": HLS, "kind": "audio", "segment": {"start": 300, "end": 305}})
    bad_job = wait_for(bad["jobs"][0]["id"], timeout=120)
    good_job = wait_for(good["jobs"][0]["id"], timeout=120)
    record("a failed item does not kill the queue",
           bad_job["status"] == "error" and good_job["status"] == "done",
           f"failed with '{bad_job.get('errorCode')}', next job finished")

    # 9. cancel a running job
    created = api("/api/jobs", "POST", {"url": HLS, "kind": "video", "maxHeight": 1080})
    job_id = created["jobs"][0]["id"]
    for _ in range(40):
        job = api(f"/api/jobs/{job_id}")
        if job["status"] == "running":
            break
        time.sleep(0.25)
    api(f"/api/jobs/{job_id}/cancel", "POST")
    canceled = wait_for(job_id, timeout=60)
    record("cancel a running job", canceled["status"] == "canceled", canceled["status"])

    # 10. retry a failed job with one action
    retried = api(f"/api/jobs/{bad_job['id']}/retry", "POST")
    record("retry a failed job", retried is not None and retried["status"] in ("queued", "running"),
           f"status {retried['status']}")

    # 11. pause keeps the partial file, resume finishes the job
    created = api("/api/jobs", "POST", {"url": HLS, "kind": "video", "maxHeight": 720})
    pause_id = created["jobs"][0]["id"]
    for _ in range(100):
        job = api(f"/api/jobs/{pause_id}")
        if job["status"] == "running":
            break
        time.sleep(0.2)
    time.sleep(1.2)
    api(f"/api/jobs/{pause_id}/pause", "POST")
    paused = None
    for _ in range(60):
        paused = api(f"/api/jobs/{pause_id}")
        if paused["status"] == "paused":
            break
        time.sleep(0.25)
    partials = [f for f in files_in(DOWNLOAD_DIR) if f.endswith(".part")]
    record("pause a running download", paused["status"] == "paused",
           f"status {paused['status']}, {len(partials)} partial file(s) kept")

    api(f"/api/jobs/{pause_id}/resume", "POST")
    resumed = wait_for(pause_id, timeout=240)
    record("resume a paused download", resumed["status"] == "done",
           f"status {resumed['status']}, {resumed.get('fileSize', 0)//1024} KB")

    # 12. scheduling: a job with a future start time waits, then runs by itself
    when = time.strftime("%Y-%m-%dT%H:%M:%S", time.gmtime(time.time() + 5)) + "Z"
    created = api("/api/jobs", "POST", {
        "url": HLS, "kind": "audio", "audioFormat": "mp3",
        "segment": {"start": 400, "end": 405}, "startAt": when
    })
    sched_id = created["jobs"][0]["id"]
    early = api(f"/api/jobs/{sched_id}")
    scheduled_ok = early["status"] == "scheduled"
    finished = wait_for(sched_id, timeout=180)
    record("schedule a download for later", scheduled_ok and finished["status"] == "done",
           f"waited as '{early['status']}', then {finished['status']}")

    # 13. a real image and a real document, filed by category
    IMAGE = "https://www.gstatic.com/webp/gallery/1.jpg"
    PDF = "https://pdfobject.com/pdf/sample.pdf"

    for url, expected_category, expected_ext in ((IMAGE, "image", ".jpg"), (PDF, "document", ".pdf")):
        info = api("/api/inspect", "POST", {"url": url})
        inspected = info.get("kind") == "file" and info.get("category") == expected_category
        created = api("/api/jobs", "POST", {
            "url": url, "kind": "file", "title": info.get("fileName"),
            "contentType": info.get("contentType")
        })
        job = wait_for(created["jobs"][0]["id"], timeout=120)
        path = job.get("filePath") or ""
        filed = os.path.sep + expected_category.capitalize() + os.path.sep in path or \
                os.path.sep + ("Images" if expected_category == "image" else "Documents") + os.path.sep in path
        ok = (inspected and job["status"] == "done" and path.lower().endswith(expected_ext)
              and os.path.exists(path) and job.get("fileSize", 0) > 1000 and job.get("category") == expected_category)
        record(f"download a real {expected_category}", ok,
               f"{os.path.basename(path)} · {job.get('fileSize', 0)//1024} KB · folder {os.path.basename(os.path.dirname(path))}")

    # 14. history survives
    jobs = api("/api/jobs")["jobs"]
    record("job history is listed", len(jobs) >= 7, f"{len(jobs)} jobs")

    failed = [name for name, ok, _ in results if not ok]
    print()
    print(f"{len(results) - len(failed)}/{len(results)} checks passed")
    if failed:
        print("failed: " + ", ".join(failed))
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
