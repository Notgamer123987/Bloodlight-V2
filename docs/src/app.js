import { fetchLatestRelease, formatBytes, formatDate, RELEASES_PAGE_URL } from "./release-service.js";
import { renderMarkdownSafe } from "./markdown.js";

const SCREENSHOTS = [
  {
    src: "assets/img/launcher-aurora.png",
    title: "Launcher — Aurora Liquid Glass",
    desc: "Real-time behind-window blur with rounded corners, bundled Inter typography, and typo-tolerant ranking showing Google Chrome #1 for “chom”.",
    alt: "Bloodlight V2 Aurora Liquid Glass launcher showing Google Chrome and Chrome Remote Desktop results for chom",
  },
  {
    src: "assets/img/launcher-dark.png",
    title: "Typo-Tolerant Search — Dark Liquid Glass",
    desc: "Minimal macOS Spotlight-inspired dark glass appearance with Damerau-Levenshtein fuzzy matching across installed apps, files, and bookmarks.",
    alt: "Bloodlight V2 Dark Liquid Glass launcher showing Google Chrome #1 when typing chom",
  },
  {
    src: "assets/img/launcher-blood.png",
    title: "Blood Theme — Crimson Obsidian",
    desc: "Deep obsidian glass accented with subtle crimson glow matching the redesigned Bloodlight Settings window.",
    alt: "Bloodlight V2 Blood crimson theme showing Google Chrome result",
  },
  {
    src: "assets/img/settings-general.png",
    title: "Settings — General (Redesigned)",
    desc: "Frameless dark acrylic title bar, 12 navigation sections, custom crimson toggles, dropdowns, and glowing range sliders for hotkey and search tuning.",
    alt: "Bloodlight V2 frameless dark obsidian and crimson Settings window on the General tab",
  },
  {
    src: "assets/img/settings-appearance.png",
    title: "Settings — Appearance & Themes",
    desc: "Switch between Light, Blood, Transparent, Dark, Aurora, and System themes, tweak accent color, opacity, Liquid Glass blur, and smooth animations.",
    alt: "Bloodlight V2 Settings window on the Appearance tab showing theme, accent color, opacity, and blur controls",
  },
  {
    src: "assets/img/launcher-transparent.png",
    title: "Transparent Glass — Empty State",
    desc: "Ultra-clean translucent pill sitting quietly above your wallpaper until you start typing — zero clutter, zero dashboard panels.",
    alt: "Bloodlight V2 Transparent Liquid Glass empty Bloodlight Search bar",
  },
];

const $ = (id) => document.getElementById(id);

/* Sticky header & scroll state */
function initHeader() {
  const header = $("siteHeader");
  const toggle = $("menuToggle");
  const drawer = $("mobileDrawer");

  const onScroll = () => header.classList.toggle("is-scrolled", window.scrollY > 18);
  onScroll();
  window.addEventListener("scroll", onScroll, { passive: true });

  const closeMenu = () => {
    toggle.setAttribute("aria-expanded", "false");
    drawer.hidden = true;
  };

  toggle.addEventListener("click", () => {
    const open = toggle.getAttribute("aria-expanded") !== "true";
    toggle.setAttribute("aria-expanded", String(open));
    drawer.hidden = !open;
  });

  drawer.querySelectorAll("a").forEach((link) => link.addEventListener("click", closeMenu));
  window.addEventListener("keydown", (e) => {
    if (e.key === "Escape" && !drawer.hidden) closeMenu();
  });
}

/* Cursor-responsive subtle glow */
function initCursorGlow() {
  const glow = $("cursorGlow");
  if (!glow || window.matchMedia("(prefers-reduced-motion: reduce)").matches) return;
  if (!window.matchMedia("(pointer: fine)").matches) return;

  let raf = null;
  let px = 0;
  let py = 0;
  let visible = false;

  window.addEventListener("pointermove", (e) => {
    px = e.clientX;
    py = e.clientY;
    if (!visible) {
      visible = true;
      glow.style.opacity = "1";
    }
    if (!raf) {
      raf = requestAnimationFrame(() => {
        glow.style.left = `${px}px`;
        glow.style.top = `${py}px`;
        raf = null;
      });
    }
  }, { passive: true });

  document.addEventListener("pointerleave", () => {
    visible = false;
    glow.style.opacity = "0";
  });
}

/* Scroll reveal */
function initReveal() {
  const els = document.querySelectorAll(".reveal");
  if (window.matchMedia("(prefers-reduced-motion: reduce)").matches || !("IntersectionObserver" in window)) {
    els.forEach((el) => el.classList.add("is-visible"));
    return;
  }
  const io = new IntersectionObserver((entries) => {
    entries.forEach((entry) => {
      if (entry.isIntersecting) {
        entry.target.classList.add("is-visible");
        io.unobserve(entry.target);
      }
    });
  }, { threshold: 0.12 });
  els.forEach((el) => io.observe(el));
}

/* Hero theme preview switcher */
function initHeroThemeSwitcher() {
  const img = $("heroThemeImage");
  const note = $("heroThemeNote");
  const caption = $("heroThemeCaption");
  const buttons = document.querySelectorAll(".theme-chip");

  buttons.forEach((btn) => {
    btn.addEventListener("click", () => {
      const src = btn.dataset.src;
      if (!src || img.getAttribute("src") === src) return;

      buttons.forEach((b) => {
        const active = b === btn;
        b.classList.toggle("is-active", active);
        b.setAttribute("aria-selected", String(active));
      });

      img.classList.add("is-swapping");
      const loader = new Image();
      loader.onload = () => {
        img.src = src;
        img.alt = btn.dataset.alt || "";
        note.textContent = btn.dataset.note || "";
        caption.textContent = btn.dataset.note || "";
        requestAnimationFrame(() => img.classList.remove("is-swapping"));
      };
      loader.onerror = () => img.classList.remove("is-swapping");
      loader.src = src;
    });
  });
}

/* Product showcase gallery + accessible lightbox */
function initShowcase() {
  const tabs = document.querySelectorAll(".sc-tab");
  const img = $("showcaseImg");
  const title = $("showcaseTitle");
  const desc = $("showcaseDesc");
  const counter = $("scCounter");
  const prev = $("scPrev");
  const next = $("scNext");
  const zoomBtn = $("showcaseZoomBtn");
  const dialog = $("lightbox");
  const lbImg = $("lightboxImg");
  const lbCap = $("lightboxCaption");
  const lbClose = $("lightboxClose");

  let idx = 0;

  const show = (nextIndex) => {
    idx = (nextIndex + SCREENSHOTS.length) % SCREENSHOTS.length;
    const item = SCREENSHOTS[idx];
    tabs.forEach((t, i) => {
      const active = i === idx;
      t.classList.toggle("is-active", active);
      t.setAttribute("aria-selected", String(active));
    });
    img.style.opacity = "0.25";
    const loader = new Image();
    loader.onload = () => {
      img.src = item.src;
      img.alt = item.alt;
      title.textContent = item.title;
      desc.textContent = item.desc;
      counter.textContent = `${idx + 1} / ${SCREENSHOTS.length}`;
      img.style.opacity = "1";
    };
    loader.src = item.src;
  };

  tabs.forEach((tab) => {
    tab.addEventListener("click", () => show(Number(tab.dataset.index || 0)));
  });
  prev.addEventListener("click", () => show(idx - 1));
  next.addEventListener("click", () => show(idx + 1));

  zoomBtn.addEventListener("click", () => {
    const item = SCREENSHOTS[idx];
    lbImg.src = item.src;
    lbImg.alt = item.alt;
    lbCap.textContent = `${item.title} — ${item.desc}`;
    if (typeof dialog.showModal === "function") dialog.showModal();
  });

  lbClose.addEventListener("click", () => dialog.close());
  dialog.addEventListener("click", (e) => {
    if (e.target === dialog) dialog.close();
  });
}

/* Developer Toolbox click-to-copy chips */
function initToolboxCopy() {
  const toast = $("copyToast");
  let timer = null;

  document.querySelectorAll(".prefix-chip").forEach((chip) => {
    chip.addEventListener("click", async () => {
      const text = chip.dataset.copy || "";
      try {
        await navigator.clipboard.writeText(text);
        toast.textContent = `Copied "${text}" — paste it into Bloodlight Search (Alt + Space).`;
      } catch {
        toast.textContent = `Type "${text}" inside Bloodlight Search (Alt + Space).`;
      }
      clearTimeout(timer);
      timer = setTimeout(() => { toast.textContent = ""; }, 3200);
    });
  });
}

/* Copy SHA-256 checksum */
let currentInstallerHash = "";
function initHashCopy() {
  const btn = $("copyHashBtn");
  btn.addEventListener("click", async () => {
    if (!currentInstallerHash) return;
    try {
      await navigator.clipboard.writeText(currentInstallerHash);
      const prev = btn.textContent;
      btn.textContent = "Copied";
      setTimeout(() => { btn.textContent = prev; }, 1800);
    } catch {
      btn.textContent = "Select manually";
      setTimeout(() => { btn.textContent = "Copy"; }, 1800);
    }
  });
}

/* Bind live GitHub Release data to every CTA, spec row, and What's New card */
function setAnchorDownload(anchor, asset, labelText) {
  anchor.href = asset.url;
  anchor.setAttribute("download", asset.name);
  anchor.removeAttribute("target");
  anchor.removeAttribute("rel");
  anchor.removeAttribute("aria-disabled");
  anchor.setAttribute("aria-label", labelText);
}

function setAnchorExternal(anchor, url, labelText) {
  anchor.href = url;
  anchor.removeAttribute("download");
  anchor.setAttribute("target", "_blank");
  anchor.setAttribute("rel", "noopener noreferrer");
  anchor.removeAttribute("aria-disabled");
  anchor.setAttribute("aria-label", labelText);
}

function renderReleaseFallback(kind, message) {
  const pill = $("heroReleasePill");
  const pillText = $("heroReleaseText");
  const heroBlock = $("heroInstallBlock");
  const heroBtn = $("heroInstallBtn");
  const heroLabel = $("heroInstallLabel");
  const heroMeta = $("heroInstallMeta");
  const portableLink = $("heroPortableLink");
  const portableSep = $("heroPortableSep");
  const navBtn = $("navInstallBtn");
  const mobileBtn = $("mobileInstallBtn");

  const dlBtn = $("dlInstallBtn");
  const dlLabel = $("dlInstallLabel");
  const dlPortable = $("dlPortableBtn");
  const dlNote = $("dlStatusNote");

  const relPanel = $("releasePanel");
  const relTag = $("relTag");
  const relDate = $("relDate");
  const relTitle = $("relTitle");
  const relBody = $("relBody");
  const relAssets = $("relAssets");
  const relRetry = $("relRetryBtn");
  const relPrev = $("relPreviousWrap");

  pill.classList.add("is-error");
  pillText.textContent = kind === "empty" ? "No published releases yet" : "View latest release on GitHub";

  heroBlock.dataset.state = kind;
  setAnchorExternal(heroBtn, RELEASES_PAGE_URL, "Open GitHub Releases page");
  setAnchorExternal(navBtn, RELEASES_PAGE_URL, "Open GitHub Releases page");
  setAnchorExternal(mobileBtn, RELEASES_PAGE_URL, "Open GitHub Releases page");
  setAnchorExternal(dlBtn, RELEASES_PAGE_URL, "Open GitHub Releases page");

  heroLabel.textContent = "Open GitHub Releases";
  dlLabel.textContent = "Open GitHub Releases";
  portableLink.hidden = true;
  portableSep.hidden = true;
  dlPortable.hidden = true;

  heroMeta.replaceChildren();
  const span = document.createElement("span");
  span.className = kind === "empty" ? "meta-warn" : "meta-err";
  span.textContent = message;
  heroMeta.appendChild(span);

  dlNote.textContent = message;
  $("specVersion").textContent = kind === "empty" ? "None published" : "Unavailable";
  $("specExeName").textContent = "—";
  $("specExeSize").textContent = "—";
  $("specZipInfo").textContent = "—";
  $("specExeHash").textContent = "Check release page on GitHub";
  $("copyHashBtn").hidden = true;

  relPanel.dataset.state = kind;
  relTag.textContent = kind === "empty" ? "No release" : "Offline / API error";
  relDate.textContent = "";
  relTitle.textContent = kind === "empty" ? "No published releases found" : "Could not load live release notes";
  relBody.replaceChildren();
  const p = document.createElement("p");
  p.textContent = message;
  relBody.appendChild(p);
  relAssets.hidden = true;
  relRetry.hidden = kind === "empty";
  relPrev.hidden = false;
}

function renderReleaseSuccess(data) {
  const { release, assets } = data;
  const { installer, portable, all } = assets;

  const pill = $("heroReleasePill");
  const pillText = $("heroReleaseText");
  const heroBlock = $("heroInstallBlock");
  const heroBtn = $("heroInstallBtn");
  const heroLabel = $("heroInstallLabel");
  const heroMeta = $("heroInstallMeta");
  const portableLink = $("heroPortableLink");
  const portableSep = $("heroPortableSep");
  const navBtn = $("navInstallBtn");
  const mobileBtn = $("mobileInstallBtn");

  const dlBtn = $("dlInstallBtn");
  const dlLabel = $("dlInstallLabel");
  const dlPortable = $("dlPortableBtn");
  const dlPortableLabel = $("dlPortableLabel");
  const dlNote = $("dlStatusNote");

  pill.classList.remove("is-error");
  pillText.textContent = `${release.tagName} · ${release.prerelease ? "Pre-release" : "Latest Release"}`;
  pill.href = "#releases";

  heroMeta.replaceChildren();
  if (installer) {
    const sizeText = formatBytes(installer.size);
    heroBlock.dataset.state = "ready";
    heroLabel.textContent = "Install Bloodlight";
    dlLabel.textContent = `Install Bloodlight (${release.tagName})`;
    setAnchorDownload(heroBtn, installer, `Install Bloodlight ${release.tagName} (${sizeText})`);
    setAnchorDownload(navBtn, installer, `Install Bloodlight ${release.tagName}`);
    setAnchorDownload(mobileBtn, installer, `Install Bloodlight ${release.tagName}`);
    setAnchorDownload(dlBtn, installer, `Download ${installer.name} (${sizeText})`);

    const meta = document.createElement("span");
    meta.className = "meta-ok";
    meta.textContent = `${release.tagName} · ${installer.name}${sizeText ? ` · ${sizeText}` : ""}`;
    heroMeta.appendChild(meta);

    dlNote.textContent = `Downloads ${installer.name}${sizeText ? ` (${sizeText})` : ""} directly from GitHub Releases.`;
    $("specExeName").textContent = installer.name;
    $("specExeSize").textContent = sizeText || "Unknown";

    currentInstallerHash = installer.sha256 || "";
    $("specExeHash").textContent = currentInstallerHash || "Not provided by GitHub for this asset";
    $("copyHashBtn").hidden = !currentInstallerHash;
  } else {
    heroBlock.dataset.state = "no-exe";
    heroLabel.textContent = "View Releases on GitHub";
    dlLabel.textContent = "View Releases on GitHub";
    setAnchorExternal(heroBtn, release.htmlUrl, "Windows installer not available yet — open GitHub Releases");
    setAnchorExternal(navBtn, release.htmlUrl, "Open GitHub Releases");
    setAnchorExternal(mobileBtn, release.htmlUrl, "Open GitHub Releases");
    setAnchorExternal(dlBtn, release.htmlUrl, "Open GitHub Releases");

    const warn = document.createElement("span");
    warn.className = "meta-warn";
    warn.textContent = `The Windows installer (.exe) is not attached to ${release.tagName} yet.`;
    heroMeta.appendChild(warn);

    dlNote.textContent = "No .exe installer found in the latest release. Open Releases to see available files or source code.";
    $("specExeName").textContent = "Not available yet";
    $("specExeSize").textContent = "—";
    currentInstallerHash = "";
    $("specExeHash").textContent = "—";
    $("copyHashBtn").hidden = true;
  }

  if (portable) {
    const zipSize = formatBytes(portable.size);
    portableLink.hidden = false;
    portableSep.hidden = false;
    portableLink.textContent = `Download Portable (${zipSize || ".zip"})`;
    setAnchorDownload(portableLink, portable, `Download portable archive ${portable.name}`);

    dlPortable.hidden = false;
    dlPortableLabel.textContent = `Download Portable (${zipSize || ".zip"})`;
    setAnchorDownload(dlPortable, portable, `Download portable archive ${portable.name}`);

    $("specZipInfo").textContent = `${portable.name}${zipSize ? ` (${zipSize})` : ""}`;
  } else {
    portableLink.hidden = true;
    portableSep.hidden = true;
    dlPortable.hidden = true;
    $("specZipInfo").textContent = "Not included in this release";
  }

  $("specVersion").textContent = release.tagName;

  // What's New card
  $("releasePanel").dataset.state = "ok";
  $("relTag").textContent = release.tagName;
  $("relDate").textContent = release.publishedAt ? `Published ${formatDate(release.publishedAt)}` : "";
  $("relTitle").textContent = release.name;
  $("relPageLink").href = release.htmlUrl;
  $("relRetryBtn").hidden = true;
  $("relPreviousWrap").hidden = false;

  renderMarkdownSafe($("relBody"), release.body);

  const assetsBox = $("relAssets");
  assetsBox.replaceChildren();
  if (all.length > 0) {
    all.forEach((asset) => {
      const a = document.createElement("a");
      a.className = "asset-row";
      a.href = asset.url;
      a.setAttribute("download", asset.name);

      const left = document.createElement("div");
      const nameEl = document.createElement("strong");
      nameEl.textContent = asset.name;
      const metaEl = document.createElement("span");
      const parts = [];
      if (asset.size) parts.push(formatBytes(asset.size));
      if (asset.sha256) parts.push(`SHA-256: ${asset.sha256.slice(0, 12)}…`);
      metaEl.textContent = parts.join(" · ") || "Release asset";
      left.appendChild(nameEl);
      left.appendChild(metaEl);

      const kind = document.createElement("span");
      kind.className = "asset-kind";
      kind.textContent = /\.exe$/i.test(asset.name)
        ? "Installer (.exe)"
        : /\.zip$/i.test(asset.name)
          ? "Portable (.zip)"
          : "Asset";

      a.appendChild(left);
      a.appendChild(kind);
      assetsBox.appendChild(a);
    });
    assetsBox.hidden = false;
  } else {
    assetsBox.hidden = true;
  }
}

async function loadRelease(forceRefresh = false) {
  const result = await fetchLatestRelease({ forceRefresh });
  if (result.status === "ok") {
    renderReleaseSuccess(result);
  } else {
    renderReleaseFallback(result.status, result.message);
  }
}

function init() {
  $("yearNow").textContent = String(new Date().getFullYear());
  initHeader();
  initCursorGlow();
  initReveal();
  initHeroThemeSwitcher();
  initShowcase();
  initToolboxCopy();
  initHashCopy();

  $("relRetryBtn").addEventListener("click", () => {
    $("relRetryBtn").hidden = true;
    $("relTitle").textContent = "Retrying GitHub Releases API…";
    loadRelease(true);
  });

  loadRelease(false);
}

init();
