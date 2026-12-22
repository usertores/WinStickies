(() => {
  "use strict";

  const THEME_KEY = "winstickies-theme";
  const root = document.documentElement;

  /* ------------------------------------------------------------------------
     1. Light / Dark Theme Toggle (persisted in localStorage)
     ------------------------------------------------------------------------ */
  function getEffectiveTheme() {
    if (root.dataset.theme === "dark" || root.dataset.theme === "light") {
      return root.dataset.theme;
    }
    return window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
  }

  function updateThemeButton(btn) {
    if (!btn) return;
    const isDark = getEffectiveTheme() === "dark";
    btn.setAttribute("aria-pressed", String(isDark));
    btn.setAttribute("aria-label", isDark ? "Switch to light theme" : "Switch to dark theme");
    btn.title = isDark ? "Switch to light theme" : "Switch to dark theme";
  }

  const themeToggleBtn = document.querySelector("[data-theme-toggle]");
  if (themeToggleBtn) {
    updateThemeButton(themeToggleBtn);
    themeToggleBtn.addEventListener("click", () => {
      const next = getEffectiveTheme() === "dark" ? "light" : "dark";
      root.dataset.theme = next;
      try {
        localStorage.setItem(THEME_KEY, next);
      } catch {
        // Ignore storage errors in restricted browsing contexts.
      }
      updateThemeButton(themeToggleBtn);
    });
  }

  /* ------------------------------------------------------------------------
     2. Responsive Mobile Navigation Drawer
     ------------------------------------------------------------------------ */
  const menuBtn = document.querySelector("[data-menu-toggle]");
  const navLinks = document.querySelector("[data-nav-links]");
  if (menuBtn && navLinks) {
    const closeMenu = () => {
      navLinks.classList.remove("is-open");
      menuBtn.setAttribute("aria-expanded", "false");
    };

    menuBtn.addEventListener("click", () => {
      const open = navLinks.classList.toggle("is-open");
      menuBtn.setAttribute("aria-expanded", String(open));
    });

    navLinks.querySelectorAll("a").forEach((link) => {
      link.addEventListener("click", closeMenu);
    });

    document.addEventListener("keydown", (event) => {
      if (event.key === "Escape") closeMenu();
    });
  }

  /* ------------------------------------------------------------------------
     3. Quick Install Command Tabs & Copy to Clipboard
     ------------------------------------------------------------------------ */
  const installCommands = {
    powershell: {
      command:
        "git clone https://github.com/usertores/WinStickies.git; cd WinStickies; .\\scripts\\Install-WinStickies.ps1",
      meta: "No admin required · Installs to %LocalAppData%\\Programs\\WinStickies",
      note: "Requires Windows 11 (x64), .NET 10 SDK & Node.js 20+. Includes Start Menu shortcut & clean uninstaller."
    },
    winget: {
      command: "winget install WinStickies",
      meta: "Coming soon · Available once published to Microsoft Store",
      note: "Microsoft Store packaging is in progress. Meanwhile, grab the latest release on GitHub or use the PowerShell tab."
    },
    source: {
      command:
        "cd src\\editor-web; npm install; npm run build; cd ..\\..; dotnet run --project src\\WinStickies.App",
      meta: "Developer run · Builds TipTap editor & launches WPF app",
      note: "Runs directly from source on .NET 10 with all 233 xUnit core tests available via dotnet test."
    }
  };

  const tabButtons = document.querySelectorAll("[data-install-tab]");
  const cmdTextEl = document.querySelector("[data-install-cmd]");
  const cmdMetaEl = document.querySelector("[data-install-meta]");
  const cmdNoteEl = document.querySelector("[data-install-note]");
  const copyBtn = document.querySelector("[data-copy-cmd]");
  const copyLiveRegion = document.querySelector("[data-copy-status]");

  let activeCommand = installCommands.powershell.command;

  tabButtons.forEach((btn) => {
    btn.addEventListener("click", () => {
      const key = btn.getAttribute("data-install-tab");
      const entry = key ? installCommands[key] : null;
      if (!entry) return;

      tabButtons.forEach((b) => b.setAttribute("aria-selected", String(b === btn)));
      activeCommand = entry.command;

      if (cmdTextEl) cmdTextEl.textContent = entry.command;
      if (cmdMetaEl) cmdMetaEl.textContent = entry.meta;
      if (cmdNoteEl) cmdNoteEl.textContent = entry.note;
    });
  });

  if (copyBtn) {
    let resetTimer = null;
    copyBtn.addEventListener("click", async () => {
      const labelEl = copyBtn.querySelector("[data-copy-label]");
      try {
        await navigator.clipboard.writeText(activeCommand);
      } catch {
        const area = document.createElement("textarea");
        area.value = activeCommand;
        area.setAttribute("readonly", "");
        area.style.position = "fixed";
        area.style.opacity = "0";
        document.body.appendChild(area);
        area.select();
        document.execCommand("copy");
        document.body.removeChild(area);
      }

      copyBtn.classList.add("copied");
      if (labelEl) labelEl.textContent = "Copied!";
      if (copyLiveRegion) copyLiveRegion.textContent = "Install command copied to clipboard.";

      clearTimeout(resetTimer);
      resetTimer = window.setTimeout(() => {
        copyBtn.classList.remove("copied");
        if (labelEl) labelEl.textContent = "Copy";
      }, 2000);
    });
  }

  /* ------------------------------------------------------------------------
     4. Interactive Sticky Note Playground (Window Shade + 6 Themes + Opacity)
     ------------------------------------------------------------------------ */
  const demoNote = document.querySelector("[data-demo-note]");
  if (demoNote) {
    const header = demoNote.querySelector("[data-demo-header]");
    const shadeToggleBtns = document.querySelectorAll("[data-shade-toggle]");
    const pinBtn = demoNote.querySelector("[data-pin-toggle]");
    const swatchBtns = document.querySelectorAll("[data-note-swatch]");
    const opacityInput = document.querySelector("[data-opacity-slider]");
    const opacityOutput = document.querySelector("[data-opacity-value]");
    const stageHint = document.querySelector("[data-stage-hint]");
    const themeNameOutput = document.querySelector("[data-theme-name]");

    const themeLabels = {
      yellow: "Yellow · #FFF2AB",
      green: "Green · #CBF1C4",
      pink: "Pink · #FFCCE5",
      purple: "Purple · #E7CFFF",
      blue: "Blue · #CDE9FF",
      gray: "Charcoal · #333333"
    };

    function setCollapsed(collapsed) {
      demoNote.classList.toggle("is-collapsed", collapsed);
      shadeToggleBtns.forEach((btn) => {
        btn.setAttribute("aria-pressed", String(collapsed));
        const textSpan = btn.querySelector("[data-shade-btn-label]");
        if (textSpan) {
          textSpan.textContent = collapsed ? "Expand Note" : "Roll Up (Window Shade)";
        }
      });
      if (stageHint) {
        stageHint.textContent = collapsed
          ? "Collapsed to 32 px strip — double-click title bar to restore ↓"
          : "Double-click the note title bar to test Window Shade ↑";
      }
    }

    if (header) {
      header.addEventListener("dblclick", (event) => {
        if (event.target.closest("button")) return;
        setCollapsed(!demoNote.classList.contains("is-collapsed"));
      });
    }

    shadeToggleBtns.forEach((btn) => {
      btn.addEventListener("click", () => {
        setCollapsed(!demoNote.classList.contains("is-collapsed"));
      });
    });

    if (pinBtn) {
      pinBtn.addEventListener("click", () => {
        const pinned = pinBtn.getAttribute("aria-pressed") !== "true";
        pinBtn.setAttribute("aria-pressed", String(pinned));
        pinBtn.title = pinned ? "Always on top: On" : "Always on top: Off";
      });
    }

    swatchBtns.forEach((btn) => {
      btn.addEventListener("click", () => {
        const theme = btn.getAttribute("data-note-swatch");
        if (!theme) return;
        demoNote.setAttribute("data-note-theme", theme);
        swatchBtns.forEach((b) => b.setAttribute("aria-pressed", String(b === btn)));
        if (themeNameOutput && themeLabels[theme]) {
          themeNameOutput.textContent = themeLabels[theme];
        }
      });
    });

    if (opacityInput) {
      opacityInput.addEventListener("input", () => {
        const pct = Number(opacityInput.value);
        demoNote.style.opacity = String(pct / 100);
        if (opacityOutput) opacityOutput.textContent = `${pct}%`;
      });
    }
  }

  /* ------------------------------------------------------------------------
     5. Subtle Progressive Scroll Reveals
     ------------------------------------------------------------------------ */
  const prefersReduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  const revealItems = document.querySelectorAll("[data-reveal]");

  if (!prefersReduced && "IntersectionObserver" in window && revealItems.length > 0) {
    root.classList.add("js-reveal");

    const observer = new IntersectionObserver(
      (entries, obs) => {
        entries.forEach((entry) => {
          if (entry.isIntersecting) {
            entry.target.classList.add("is-visible");
            obs.unobserve(entry.target);
          }
        });
      },
      { rootMargin: "0px 0px -40px 0px", threshold: 0.08 }
    );

    revealItems.forEach((el) => observer.observe(el));
  }
})();
