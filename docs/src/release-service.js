// Live GitHub Releases API client with caching, rate-limit handling, and zero fabricated URLs.

export const REPO_OWNER = "Notgamer123987";
export const REPO_NAME = "Bloodlight-V2";
export const REPO_URL = `https://github.com/${REPO_OWNER}/${REPO_NAME}`;
export const RELEASES_PAGE_URL = `${REPO_URL}/releases`;
export const API_RELEASES_URL = `https://api.github.com/repos/${REPO_OWNER}/${REPO_NAME}/releases?per_page=10`;

const CACHE_KEY = "bloodlight_v2_release_cache_v1";
const CACHE_TTL_MS = 10 * 60 * 1000; // 10 minutes

export function formatBytes(bytes) {
  if (!Number.isFinite(bytes) || bytes <= 0) return "";
  const units = ["B", "KB", "MB", "GB"];
  let value = bytes;
  let i = 0;
  while (value >= 1024 && i < units.length - 1) {
    value /= 1024;
    i++;
  }
  return `${value.toFixed(i === 0 ? 0 : 2)} ${units[i]}`;
}

export function formatDate(iso) {
  if (!iso) return "";
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return "";
  return d.toLocaleDateString(undefined, { year: "numeric", month: "long", day: "numeric" });
}

function isSafeGithubDownloadUrl(url) {
  try {
    const parsed = new URL(url);
    return parsed.protocol === "https:" && (
      parsed.hostname === "github.com" ||
      parsed.hostname === "objects.githubusercontent.com"
    );
  } catch {
    return false;
  }
}

function normalizeDigest(digest) {
  if (typeof digest !== "string") return "";
  return digest.startsWith("sha256:") ? digest.slice(7).toUpperCase() : digest.toUpperCase();
}

export function selectReleaseAssets(release) {
  const assets = Array.isArray(release?.assets) ? release.assets : [];
  const safeAssets = assets.filter((a) => a && typeof a.name === "string" && isSafeGithubDownloadUrl(a.browser_download_url));

  // Prefer Setup/Installer .exe over any other .exe
  const exeCandidates = safeAssets.filter((a) => /\.exe$/i.test(a.name));
  const installer = exeCandidates.find((a) => /setup|install/i.test(a.name)) || exeCandidates[0] || null;

  const zipCandidates = safeAssets.filter((a) => /\.zip$/i.test(a.name));
  const portable = zipCandidates.find((a) => /win|x64|portable/i.test(a.name)) || zipCandidates[0] || null;

  return {
    installer: installer ? {
      name: installer.name,
      size: installer.size || 0,
      url: installer.browser_download_url,
      sha256: normalizeDigest(installer.digest),
    } : null,
    portable: portable ? {
      name: portable.name,
      size: portable.size || 0,
      url: portable.browser_download_url,
      sha256: normalizeDigest(portable.digest),
    } : null,
    all: safeAssets.map((a) => ({
      name: a.name,
      size: a.size || 0,
      url: a.browser_download_url,
      sha256: normalizeDigest(a.digest),
    })),
  };
}

function readCache() {
  try {
    const raw = sessionStorage.getItem(CACHE_KEY);
    if (!raw) return null;
    const parsed = JSON.parse(raw);
    if (!parsed || Date.now() - parsed.savedAt > CACHE_TTL_MS) return null;
    return parsed.data;
  } catch {
    return null;
  }
}

function writeCache(data) {
  try {
    sessionStorage.setItem(CACHE_KEY, JSON.stringify({ savedAt: Date.now(), data }));
  } catch {
    // sessionStorage unavailable or full; ignore safely.
  }
}

export async function fetchLatestRelease({ forceRefresh = false } = {}) {
  if (!forceRefresh) {
    const cached = readCache();
    if (cached) return { ...cached, fromCache: true };
  }

  const controller = new AbortController();
  const timeoutId = setTimeout(() => controller.abort(), 10000);

  try {
    const resp = await fetch(API_RELEASES_URL, {
      signal: controller.signal,
      headers: { Accept: "application/vnd.github+json" },
    });

    if (resp.status === 403 && resp.headers.get("x-ratelimit-remaining") === "0") {
      return {
        status: "rate_limited",
        message: "GitHub API rate limit reached. Open the Releases page directly to download.",
      };
    }

    if (!resp.ok) {
      return {
        status: "error",
        message: `Could not reach GitHub Releases (HTTP ${resp.status}).`,
      };
    }

    const list = await resp.json();
    if (!Array.isArray(list)) {
      return { status: "error", message: "Unexpected response format from GitHub." };
    }

    const published = list.filter((r) => r && !r.draft);
    if (published.length === 0) {
      const result = { status: "empty", message: "No published releases found yet." };
      writeCache(result);
      return result;
    }

    const latest = published.find((r) => !r.prerelease) || published[0];
    const assets = selectReleaseAssets(latest);
    const result = {
      status: "ok",
      release: {
        tagName: String(latest.tag_name || ""),
        name: String(latest.name || latest.tag_name || "Latest Release"),
        body: String(latest.body || ""),
        publishedAt: latest.published_at || latest.created_at || "",
        htmlUrl: isSafeGithubDownloadUrl(latest.html_url) ? latest.html_url : RELEASES_PAGE_URL,
        prerelease: Boolean(latest.prerelease),
        totalReleases: published.length,
      },
      assets,
    };
    writeCache(result);
    return result;
  } catch (err) {
    const isAbort = err && err.name === "AbortError";
    return {
      status: "error",
      message: isAbort
        ? "GitHub Releases request timed out. Check your connection or open Releases directly."
        : "Unable to connect to GitHub Releases right now.",
    };
  } finally {
    clearTimeout(timeoutId);
  }
}
