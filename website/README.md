# WinStickies Website (`website/`)

Zero-build static marketing site & Microsoft Store Privacy Policy for **WinStickies**, designed to deploy directly to **Cloudflare Pages** or **Cloudflare Workers Static Assets** with zero npm build steps.

## Structure

```text
website/
├── index.html                  # Landing page (SEO, JSON-LD, interactive Window Shade demo)
├── privacy.html                # Microsoft Store Privacy Policy (/privacy)
├── 404.html                    # Branded Fluent 404 page
├── styles.css                  # Windows 11 Fluent + NoteThemePalette styles (light/dark)
├── app.js                      # Theme toggle, interactive Window Shade demo, copy-to-clipboard
├── assets/                     # App icon, favicon, and high-DPI showcase screenshots
├── favicon.ico                 # Root favicon copy for direct /favicon.ico requests
├── robots.txt                  # Search crawler rules + sitemap reference
├── sitemap.xml                 # Canonical URLs for Google & Bing indexing
├── _headers                    # Cloudflare security & immutable asset caching headers
├── wrangler.jsonc              # Cloudflare Workers Static Assets config
└── .assetsignore               # Keeps wrangler.jsonc & README.md out of Workers static uploads
```

---

## 1. Deploy to Cloudflare

### Option A: Cloudflare Pages via GitHub (Recommended — auto-deploys on push)

1. Open the [Cloudflare Dashboard](https://dash.cloudflare.com/) → **Workers & Pages** → **Create** → **Pages** → **Connect to Git**.
2. Select the repository **`usertores/WinStickies`** and branch **`main`**.
3. Configure build settings:
   - **Project name:** `winstickies` *(yields `https://winstickies.pages.dev`)*
   - **Framework preset:** `None`
   - **Build command:** *(leave empty)*
   - **Build output directory:** `website`
4. Click **Save and Deploy**.
5. Verify both live URLs:
   - `https://winstickies.pages.dev/`
   - `https://winstickies.pages.dev/privacy` *(use this URL as the **Privacy Policy URL** in Microsoft Partner Center)*

### Option B: Cloudflare Workers Static Assets via Wrangler CLI

From `C:\Dog\WinStickies\website`:

```powershell
# Local preview
npx wrangler dev

# Deploy directly to Cloudflare edge
npx wrangler deploy
```

> Or preview locally without Node/Wrangler using Python:
> `python -m http.server 8788 -d website`

---

## 2. Connect a Custom Domain (Optional)

1. In Cloudflare Pages (**Custom domains** → **Set up a custom domain**), add your domain (e.g., `winstickies.app` or `winstickies.dev`).
2. Replace every occurrence of `https://winstickies.pages.dev` with your custom domain in these 4 files:
   - `website/index.html` (`canonical`, `og:url`, `og:image`, `twitter:image`, and JSON-LD URLs)
   - `website/privacy.html` (`canonical`, `og:url`, `og:image`, and JSON-LD URLs)
   - `website/sitemap.xml` (`<loc>` entries)
   - `website/robots.txt` (`Sitemap:` URL)
3. Update the **Privacy Policy URL** in Microsoft Partner Center if you switch away from `winstickies.pages.dev`.

---

## 3. SEO & Search Engine Indexing Checklist

Once deployed and publicly reachable:

1. **Google Search Console** (<https://search.google.com/search-console>):
   - Add your property (`https://winstickies.pages.dev` or your custom domain).
   - Verify via Cloudflare DNS TXT record (for custom domains) or HTML file/meta tag.
   - Submit **`sitemap.xml`** under **Indexing → Sitemaps**.
   - Use **URL Inspection → Request Indexing** on `/` and `/privacy` for fast initial discovery.
2. **Bing Webmaster Tools** (<https://www.bing.com/webmasters>):
   - Import your verified property directly from Google Search Console (takes 1 click) or add manually.
   - Submit **`sitemap.xml`**.
   - Bing powers Windows Search & Copilot answers, making Bing indexing especially valuable for a Windows 11 app.
3. **Structured Data & Rich Results Validation**:
   - Test your live URL with [Google Rich Results Test](https://search.google.com/test/rich-results) to confirm both `SoftwareApplication` and `FAQPage` JSON-LD blocks parse cleanly.
   - Test social previews on LinkedIn/X/Open Graph debuggers to verify `/assets/hero-showcase.png` renders cleanly.

---

## 4. When Microsoft Store Listing Goes Live

Once WinStickies passes Microsoft Store certification:

1. In `website/index.html`:
   - Replace the `<span class="btn-store-soon">Microsoft Store · Coming Soon</span>` element with a real `<a>` link to your Microsoft Store listing URL (`https://apps.microsoft.com/detail/<PRODUCT_ID>`).
   - Add the Store URL to `installUrl` in the `SoftwareApplication` JSON-LD block.
2. In `website/app.js`:
   - Update the `winget` tab metadata and exact package ID once published to WinGet / Microsoft Store (e.g., `winget install <ProductId>`).
   - Update the "WinGet (Soon)" tab label in `website/index.html` to "WinGet".
