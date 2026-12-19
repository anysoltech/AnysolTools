# Anysol Tools

PDF and image tools in the browser, built by **Anysol Technologies**. Stateless: no
database, no accounts, no stored files. Each upload is processed in its own
temporary folder that is deleted as soon as the result has been sent back.

Built with **ASP.NET Core on .NET 10 (LTS)** and deployed to a **Windows Azure App
Service** (`anysoltools`).

## Tools (101)

| Group | Tools |
|---|---|
| Edit & Sign | Edit PDF (text, images, rectangles, ellipses, highlight, whiteout, freehand), Sign PDF (draw / type / upload), Fill PDF Form, Header & Footer (with Bates numbering), Add Page Numbers, Watermark, Add Logo to PDF (image stamp with transparency) |
| Organize | Merge, Split (ranges, every page, every N pages, bookmarks, file size), Organize Pages (visual thumbnails across several PDFs), Reorder Pages, Remove Pages, Remove Blank Pages, Rotate, Alternate & Mix |
| Optimize | Compress, OCR (searchable scans), Grayscale, Flatten, Repair |
| Page Layout | Crop (automatic or by margins), Resize Pages, Pages per Sheet (2/4/6/9-up), PDF Booklet (print and fold, left or right binding), Split Pages in Half |
| Convert from PDF | PDF to Word, PDF to Excel, PDF to PowerPoint, PDF to JPG/PNG, PDF to Text, PDF to TIFF (multi-page, colour / gray / fax G4), Make PDF Look Scanned, Extract Images |
| Convert to PDF | JPG (and PNG, WebP, BMP, GIF, TIFF) to PDF, Text to PDF (page and line numbers) |
| Security | Protect (AES-256), Unlock, Edit Metadata, Redact (true redaction of words, emails, numbers), Compare PDF (visual diff), Remove Hidden Data (metadata, scripts, attachments, comments) |
| Text | Word Counter, Case Converter, Compare Text (line diff), Sort & Clean Lines, Find & Replace (with regex), Lorem Ipsum Generator, Text to Speech\*, Typing Speed Test\* |
| Developer | JSON Formatter, XML Formatter, Base64, URL Encode/Decode, UUID Generator (v4/v7), JWT Decoder, Timestamp Converter, CSV ⇄ JSON, Regex Tester\*, Color Converter & contrast checker\*, Number Base Converter\*, Cron Expression Explainer\* |
| Encryption | Quantum-safe Encrypt\* (files and text; password or ML-KEM-768 + X25519 public key; AES-256-GCM), Quantum-safe Signatures\* (ML-DSA-65), Password Strength Checker\*, 2FA Code Generator\* (TOTP), Hash Generator (SHA-2, SHA3, HMAC; MD5/SHA-1 marked legacy), File Checksum, Password Generator |
| QR & Barcode | QR Code Generator (link, Wi-Fi, UPI, WhatsApp, vCard, email, SMS), Barcode Generator (Code 128, EAN-13, UPC-A, Code 39, ITF, Data Matrix, PDF417), Scan QR / Barcode from an image |
| Files | Create ZIP, Extract ZIP, View ZIP Contents, CSV to Excel, Excel to CSV, Markdown to HTML, Compare Files & Folders\* (side-by-side text/code/PDF/Word/Excel/PowerPoint/hex diff with merge, folder and ZIP compare, image compare), Screen Recorder\* (screen, window or tab, with microphone) |
| Calculators | GST Invoice Generator (PDF tax invoice with CGST/SGST or IGST, amount in words), GST Calculator (CGST/SGST/IGST, cess), Loan EMI Calculator, Date & Age Calculator, Percentage Calculator, Unit Converter (incl. acre, cent, guntha, tola), Number to Words\* (lakh/crore, cheque amounts), SIP Calculator\* (SIP, step-up, lump sum), Income Tax Calculator\* (FY 2026-27, new vs old regime), FD & RD Calculator\* |
| Images | Compress Image, Resize Image, Convert Image (JPG / PNG / WebP), Rotate / Flip Image, Watermark Image, Image to Text (OCR), Crop & Flip Image\* (passport and other ratios), Remove Photo Location & Metadata\* (lossless for JPEG/PNG), Image to Base64\*, SVG to PNG\*, Photo Collage\*, Favicon Generator\* (ICO + PNG sizes + manifest), Color Palette from Image\*, Blur & Hide Parts of an Image\* (pixelate, blur, black box) |

\* Runs entirely in the browser (`wwwroot/ui/apps/`): files are not uploaded and the server does no work.

## Size and speed

- CI minifies our own scripts and styles with esbuild after `dotnet publish`; the
  pdf.js and noble files are shipped already minified.
- Versioned files (`?v=`) are compressed once with Brotli/gzip at the highest level, kept in
  memory and cached by browsers for a year; the home page and `/api/config` are compressed
  once at start-up and revalidated with an ETag.
- The home page preloads the tool list, and pdf.js loads only when a PDF is opened. Unused
  pdf.js parts (QuickJS for PDF scripts, and the non-WebAssembly image decoders) are not shipped.

## Legal pages and cookies

The footer links to a Privacy Policy, Terms of Use, Cookie Policy and the open-source
licences (`wwwroot/ui/legal.mjs`), written for India's IT Act / IT Rules and DPDP Act 2023
and for GDPR visitors. The site sets no tracking cookies; a consent notice lets visitors
choose "Essential only" or "Accept all" (which also keeps a recently used list).

Set these App Service application settings so the pages show real contact details:

| Setting | Example |
|---|---|
| `CONTACT_EMAIL` | `privacy@yourdomain.com` |
| `GRIEVANCE_OFFICER` | `Jane Doe, Grievance Officer` |
| `LEGAL_ADDRESS` | Registered office address |

Turn off *Session affinity* (ARR affinity) in the App Service configuration: the app is
stateless, and this stops Azure setting its `ARRAffinity` cookies.

## Security

- **Headers on every response:** a strict Content-Security-Policy (same-origin only, no
  inline scripts, no `eval`), HSTS over HTTPS, `X-Frame-Options: DENY`, `nosniff`,
  `Referrer-Policy`, `Permissions-Policy`, and cross-origin opener/resource policies.
  `web.config` removes the IIS `Server` and `X-Powered-By` headers and allows only GET,
  HEAD and POST.
- **Rate limiting:** `/api/tools` and `/api/inspect` allow `RATE_LIMIT_PER_MINUTE`
  requests per visitor (default 120), using the client address Azure passes in
  `X-Client-IP` / `X-Forwarded-For`. Unlock PDF has its own, much smaller bucket (a twelfth
  of that, 10 a minute by default) so the site can't be used to guess passwords.
- **Dependency updates:** Dependabot (`.github/dependabot.yml`) opens weekly pull requests
  for NuGet packages and GitHub Actions, and never moves PDFsharp onto its AGPL versions.
- **Only this site may use the API:** POSTs that browsers mark as cross-site
  (`Sec-Fetch-Site`, or a foreign `Origin`) are refused, so other websites can't use the
  server as a free backend.
- **Overload protection:** at most `MAX_CONCURRENT_JOBS` tools run at once and
  `MAX_QUEUED_JOBS` wait; beyond that the server answers "busy" before reading the upload.
  A job that runs past `TOOL_TIMEOUT_SECONDS` (default 300) is reported as too slow.
- **Real file types:** every upload's first bytes must match its extension (PDF, PNG, JPEG,
  GIF, WebP, BMP, TIFF, ZIP/Office), so renamed files never reach a parser.
- **`/.well-known/security.txt`** (RFC 9116) tells researchers how to report a problem.
- **Hostile input limits:** uploads are capped by `MAX_UPLOAD_MB`; images over 120
  megapixels are refused before decoding; PDF pages are rendered at no more than about 50
  megapixels; ZIP extraction counts the bytes actually written (500 MB cap) and rejects
  paths that escape the folder; Office files that expand more than 1000:1 are refused;
  XML is parsed with DTDs disabled; user-supplied regular expressions run with a timeout.
- **Quantum-safe cryptography:** PDF passwords use AES-256 only (never RC4 or AES-128).
  Hashes default to SHA-256/512 and SHA3 (FIPS 202); MD5 and SHA-1 are labelled legacy.
  The in-browser encryption tool uses X-Wing (ML-KEM-768, NIST FIPS 203, combined with
  X25519) and AES-256-GCM, and signatures use ML-DSA-65 (FIPS 204), through the audited
  [noble-post-quantum](https://github.com/paulmillr/noble-post-quantum) library (MIT),
  vendored in `wwwroot/vendor/noble`. Keys, passwords and files for these tools never
  leave the browser.
- **TLS:** set *Minimum inbound TLS version* to 1.3 and *HTTPS only* in the App Service
  TLS/SSL settings. Post-quantum key exchange on the TLS connection itself depends on
  Azure's front end and the visitor's browser.

Office to PDF and HTML to PDF are not offered: they need LibreOffice, which can't run
on a Windows App Service.

Notes on behaviour:

- **Whiteout** covers content visually; the text underneath is still in the file. It is
  not redaction.
- **PDF to Word** rebuilds the document as flowing, editable text (headings, paragraphs,
  tables and pictures). Complex magazine-style layouts won't be pixel-identical.
- **PDF to PowerPoint** puts each page on a slide as an image.
- **OCR** keeps the original page and adds an invisible text layer, so the file looks the
  same but becomes searchable and selectable. Languages: English, Hindi, Telugu, Tamil,
  Kannada, Marathi, Bengali, French, German, Spanish, Arabic (set in the workflow's
  `OCR_LANGS`).
- **Make PDF Look Scanned** renders each page as an image and adds tilt, paper tone,
  grain, softness, uneven lighting and a scanner-edge shadow.

## Stack

| Library | Used for | Licence |
|---|---|---|
| ASP.NET Core (.NET 10) | HTTP API, static site | MIT |
| [PDFsharp](https://github.com/empira/PDFsharp) 6.2 | Merge, split, page layout, drawing, encryption, forms | MIT |
| [PDFtoImage](https://github.com/sungaila/PDFtoImage) (PDFium + SkiaSharp) | Rendering pages | MIT / BSD |
| [SkiaSharp](https://github.com/mono/SkiaSharp) | Image processing | MIT |
| [PdfPig](https://github.com/UglyToad/PdfPig) | Text, words and embedded images | Apache-2.0 |
| [Tabula](https://github.com/BobLd/tabula-sharp) | Table detection (PDF to Excel / Word) | MIT |
| [Open XML SDK](https://github.com/dotnet/Open-XML-SDK), [ClosedXML](https://github.com/ClosedXML/ClosedXML) | Word, PowerPoint and Excel output | MIT |
| [Tesseract](https://github.com/charlesw/tesseract) + tessdata_fast | OCR (Windows x86/x64) | Apache-2.0 |
| [LibTiff.Net](https://github.com/BitMiracle/libtiff.net) | Reading and writing TIFF | BSD |
| [ZXing.Net](https://github.com/micjahn/ZXing.Net) | QR code and barcode creation and scanning | Apache-2.0 |
| [Markdig](https://github.com/xoofx/markdig) | Markdown to HTML | BSD-2-Clause |
| Liberation fonts | Text drawn into PDFs | SIL OFL 1.1 |
| [pdf.js](https://mozilla.github.io/pdf.js/) | Page previews in the editor and organizer | Apache-2.0 |

All of them are permissively licensed, so the app can be used commercially without
AGPL obligations. (PDFsharp is pinned to 6.2.x: later versions changed licence.)

The front end is plain HTML, CSS and JavaScript in `src/AnysolSuite/wwwroot/` (no build
step). It draws itself from `/api/config`, so a simple tool only needs an entry in
`Tools/Registry.cs`.

## Project layout

```
AnysolSuite.slnx
src/AnysolSuite/
  Program.cs          HTTP endpoints, upload limits, static site
  Infrastructure.cs   Settings, per-request temp folders, cleanup sweep
  Fonts.cs            Bundled fonts for PDFsharp
  Tools/Registry.cs   Tool list (names, descriptions, options shown in the UI)
  Tools/Core.cs       Shared PDF helpers (page ranges, drawing on rotated pages)
  Tools/Organize.cs   Merge, split, rotate, reorder, organize, crop, resize, n-up
  Tools/Edit.cs       Page numbers, watermark, header & footer, visual editor
  Tools/Forms.cs      Read, fill and flatten forms
  Tools/Optimize.cs   Compress, grayscale, flatten, repair, OCR
  Tools/Convert.cs    PDF to images / text / Word / Excel / PowerPoint, images to PDF, look scanned
  Tools/Images.cs     Image compress / resize / convert
  Tools/Security.cs   Protect, unlock, metadata
  wwwroot/            index.html, styles.css, app.js, ui/ (editor, organizer), vendor/pdfjs
  web.config          IIS settings for App Service (upload size limit)
tests/AnysolSuite.Tests/
  End-to-end tests for every tool, through the HTTP API
```

## Run locally

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```bash
dotnet run --project src/AnysolSuite        # http://localhost:5018
dotnet test AnysolSuite.slnx
```

OCR only appears when Tesseract's language data is present. On Windows, download it
into `src/AnysolSuite/tessdata/` (the CI workflow shows how):
`eng.traineddata` from [tessdata_fast](https://github.com/tesseract-ocr/tessdata_fast) and
`pdf.ttf` from [tesseract/tessdata](https://github.com/tesseract-ocr/tesseract/tree/main/tessdata).
The Tesseract native libraries ship for Windows only, so OCR is hidden on Linux and macOS
(and its test is skipped there); everything else runs on all three.

## Configuration (Azure App Settings / environment variables)

| Variable | Default | Meaning |
|---|---|---|
| `APP_NAME` | `Anysol Tools` | Name shown in page titles |
| `MAX_UPLOAD_MB` | `100` | Max total upload size per request (web.config allows up to 230 MB) |
| `MAX_FILES` | `30` | Max files per request |
| `MAX_CONCURRENT_JOBS` | 2 × CPU cores | Jobs processed at once; extra requests wait |
| `TEMP_DIR` | system temp | Where per-request folders are created |
| `STALE_JOB_SECONDS` | `900` | Safety sweep removes leftover job folders older than this |
| `TESSDATA_DIR` | `<app>/tessdata` | Tesseract language data |

## How files are handled

1. Each request gets a fresh folder under `TEMP_DIR/anysol-jobs/`.
2. Uploads are streamed to disk with a size cap; file types are checked by extension
   and then by actually parsing the file.
3. The result is streamed back and the whole folder is deleted right after the
   response is sent, or immediately if processing fails.
4. A background sweep removes any folder older than 15 minutes, as a safety net.

Nothing is written anywhere else, so the app scales out with no shared storage and
needs no sticky sessions.

## Deploy to Azure App Service (Windows)

Pushing to `main` runs `.github/workflows/main_anysoltools.yml`:

1. **Build** on `windows-latest`: downloads the OCR language data, runs all tests
   (including OCR), publishes the app and keeps only the Windows native libraries.
2. **Deploy**: signs in to Azure with the federated credential, asks for a 64-bit
   worker (skipped on Free/Shared plans), deploys to the `anysoltools` web app and
   checks `/healthz`.

Pull requests only build and test.

The web app's runtime stack must be **.NET 10 (LTS)** on Windows. The build runs in
either a 32-bit or a 64-bit worker; 64-bit (Basic plan or higher) gives large PDFs more
memory.

### Azure notes

- **Plan size:** B1/P0v3 works for light use; P1v3 (2 vCPU, 8 GB) is a good start for
  real traffic. Rendering, OCR and compression are CPU-heavy; scale out rather than up.
  The app is stateless, so autoscale on CPU works without extra setup. Turn off ARR
  affinity (sticky sessions) since it isn't needed.
- **Always On:** turn it on (Basic plan or higher) so the first request after a quiet
  period isn't slow.
- **Request timeout:** Azure's front end ends requests that run longer than about 230
  seconds. Very large renders at 300 dpi or long OCR jobs can hit that; lower
  `MAX_UPLOAD_MB` if needed.
- **Upload size:** IIS's limit is raised to 230 MB in `web.config`; the app's own limit
  is `MAX_UPLOAD_MB`.
- **Custom domain and HTTPS:** add it under *Custom domains*, then bind a free App
  Service managed certificate. Set *HTTPS Only* to On.
- **Health check:** set *Health check path* to `/healthz`.
