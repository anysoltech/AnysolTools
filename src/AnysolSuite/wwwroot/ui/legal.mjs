// Legal pages: Privacy Policy, Terms of Use, Cookie Policy and open-source licences.
// Written for a service run from India (IT Act 2000, IT Rules 2011/2021, DPDP Act 2023) that is also
// used from the EU/UK (GDPR, ePrivacy). The site keeps no accounts, sets no tracking cookies and runs no
// analytics or ads; the text below must be kept in step with that if any of it ever changes.
export const UPDATED = "15 December 2026";
const esc = (s) => String(s).replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));

export const PAGES = {
  privacy: "Privacy Policy",
  terms: "Terms of Use",
  cookies: "Cookie Policy",
  licenses: "Open-source licences",
};

function contact(cfg) {
  const l = cfg.legal || {};
  const email = l.contact_email ? `<a href="mailto:${esc(l.contact_email)}">${esc(l.contact_email)}</a>` : "the contact details published by Anysol Technologies";
  return { email, officer: esc(l.grievance_officer || "Grievance Officer, Anysol Technologies"), address: l.address ? esc(l.address) : "" };
}

function privacy(cfg) {
  const c = contact(cfg);
  return `
  <p>This policy explains what happens to your information when you use ${esc(cfg.app_name)} (the “Service”), operated by Anysol Technologies (“we”, “us”). In short: <b>we have no accounts, no analytics, no advertising and no tracking</b>, and the files you process are deleted straight away.</p>

  <h2>1. Files you process</h2>
  <ul>
    <li><b>Server tools.</b> When you use a tool that runs on our server, the files and text you submit are uploaded over an encrypted connection (HTTPS), stored in a temporary folder used only for your request, processed automatically, and <b>deleted as soon as the result has been sent to you</b>. If a request fails or is interrupted, an automatic clean-up deletes anything left behind within about 15 minutes.</li>
    <li>No person at Anysol Technologies looks at your files. We do not copy, keep, index, share, sell or use them to train any model.</li>
    <li><b>In-browser tools</b> (marked “In browser”, such as Compare Files, Quantum-safe Encrypt and Quantum-safe Signatures) run entirely on your device. Their files, text, passwords and keys are <b>never sent to us</b>.</li>
    <li>You are responsible for having the right to process the files you submit. Please do not use the Service for documents you are not permitted to share with a processing service.</li>
  </ul>

  <h2>2. Technical information</h2>
  <ul>
    <li><b>IP address:</b> held briefly in memory to limit how many requests one visitor can make (protection against abuse). It is not stored by our application.</li>
    <li><b>Error logs:</b> if a tool fails, we log the tool's name and the technical error, never the content of your file.</li>
    <li><b>Hosting logs:</b> the Service runs on Microsoft Azure App Service. Like any web host, Azure may record standard request data (such as IP address, time, page requested and browser type) for security and operations, under <a href="https://www.microsoft.com/privacy/privacystatement" rel="noopener" target="_blank">Microsoft's privacy statement</a>. These logs are kept for a limited time and are not used to identify or profile you.</li>
  </ul>

  <h2>3. Information stored in your browser</h2>
  <p>We set no tracking or advertising cookies. A few preferences are kept in your browser's local storage, on your device only: see the <a href="#/cookies">Cookie Policy</a>. You can clear them at any time.</p>

  <h2>4. Why we process information, and the legal basis</h2>
  <ul>
    <li>To provide the tool you asked for (performance of the service you request; under the DPDP Act 2023, the specific purpose for which you provide the data).</li>
    <li>To keep the Service secure and available (our legitimate interest in preventing abuse).</li>
  </ul>
  <p>We do not use your information for marketing, profiling or automated decisions about you.</p>

  <h2>5. Sharing</h2>
  <p>We do not sell or share personal data. The only third party involved is our hosting provider, Microsoft Azure, which processes data on our behalf. The Service is hosted in Microsoft's Central India region; Microsoft may process operational data in other countries under its own safeguards.</p>

  <h2>6. Security</h2>
  <p>Connections are encrypted with TLS. Each request is isolated in its own temporary folder and deleted afterwards. The site sends strict browser security headers, limits request rates and file sizes, and the in-browser encryption tools use post-quantum cryptography (ML-KEM, ML-DSA) and AES-256. No system is perfectly secure, so avoid uploading highly sensitive documents to any online service unless you need to; prefer the in-browser tools for those.</p>

  <h2>7. Children</h2>
  <p>The Service is not directed at children. Under Indian law a child is anyone under 18; children should use the Service only with the involvement of a parent or guardian. We do not knowingly collect data about children, and we do not track or target anyone.</p>

  <h2>8. Your rights</h2>
  <p>Depending on where you live (for example under India's Digital Personal Data Protection Act 2023, or the GDPR in the EU/UK), you may have the right to know what personal data we hold about you, to have it corrected or erased, to withdraw consent, to nominate someone to act for you, and to complain to a data protection authority (in India, the Data Protection Board of India). Because we keep no accounts and delete files immediately, we normally hold no personal data about you at all; write to us if you have any question.</p>

  <h2>9. Contact and Grievance Officer</h2>
  <p>Questions, requests and complaints about privacy or this Service can be sent to our ${c.officer}${c.address ? `, ${c.address}` : ""}, at ${c.email}. In line with the Information Technology Rules and the DPDP Act, we acknowledge complaints within 24 hours where required and aim to resolve them within 15 days.</p>

  <h2>10. Changes</h2>
  <p>If we change how the Service handles information, we will update this page and the date below before the change takes effect.</p>`;
}

function terms(cfg) {
  const c = contact(cfg);
  return `
  <p>These terms apply when you use ${esc(cfg.app_name)} (the “Service”), operated by Anysol Technologies. By using the Service you agree to them. If you do not agree, please do not use it.</p>

  <h2>1. The Service</h2>
  <p>The Service offers free online tools for documents, images, text, files, calculations and encryption. No account is needed. We may add, change, limit or withdraw tools at any time, and we apply limits (such as ${esc(cfg.max_upload_mb)} MB per upload and a number of requests per minute) to keep it fair and available.</p>

  <h2>2. Your content</h2>
  <ul>
    <li>You keep all rights in the files and text you submit and in the results. We claim no ownership of them.</li>
    <li>You give us only the permission needed to process your content to produce the result you asked for. Content is deleted afterwards as described in the <a href="#/privacy">Privacy Policy</a>.</li>
    <li>You confirm that you have the right to use the content you submit and that doing so does not break any law or anyone else's rights (including copyright, confidentiality and data protection).</li>
  </ul>

  <h2>3. Acceptable use</h2>
  <p>You must not use the Service to:</p>
  <ul>
    <li>create, alter or present documents, signatures, stamps, certificates or records in order to <b>deceive anyone or commit fraud or forgery</b>. Tools such as Edit PDF, Sign PDF, Make PDF Look Scanned and Add Logo are for legitimate editing of your own documents only;</li>
    <li>remove passwords or restrictions from documents you are not authorised to open or change;</li>
    <li>process unlawful content, including content that is obscene, defamatory, infringes intellectual property, or harms children;</li>
    <li>upload malware, attack, overload, probe or reverse-engineer the Service, or use automated means to make excessive requests;</li>
    <li>break any applicable law, including the Information Technology Act 2000 and the rules under it.</li>
  </ul>
  <p>We may block access that breaks these rules and, where the law requires, cooperate with lawful requests from authorities.</p>

  <h2>4. Results, calculators and encryption</h2>
  <ul>
    <li>Results are produced automatically. Conversions, OCR, redaction and comparisons can be imperfect: <b>check every result before you rely on it</b>, and keep your original files.</li>
    <li>Calculators (GST, EMI, SIP, unit, date and percentage) give estimates for information only. They are <b>not financial, tax or legal advice</b>; rates and rules change, so confirm figures with a qualified professional.</li>
    <li>Encrypted files and keys are your responsibility. If you lose a password or secret key, <b>no one, including us, can recover your data</b>. Signatures from the signing tool are cryptographic proofs, not a substitute for legally recognised electronic signatures where a law requires a specific type.</li>
    <li>Password strength estimates are guidance only.</li>
  </ul>

  <h2>5. No warranty</h2>
  <p>The Service is provided free of charge, “as is” and “as available”, without warranties of any kind, express or implied, including fitness for a particular purpose, accuracy and uninterrupted availability, to the fullest extent the law allows.</p>

  <h2>6. Limitation of liability</h2>
  <p>To the fullest extent permitted by law, Anysol Technologies is not liable for any indirect, incidental, special or consequential loss, or for loss of data, profits, business or goodwill, arising from your use of the Service. Our total liability for any claim relating to the Service is limited to ₹1,000 (or the equivalent). Nothing in these terms limits liability that cannot be limited by law.</p>

  <h2>7. Intellectual property</h2>
  <p>The Service's name, logo, design and code belong to Anysol Technologies, except for open-source components, which are used under their own licences (see <a href="#/licenses">Open-source licences</a>). Other product names mentioned anywhere are the property of their owners; we are not affiliated with them.</p>

  <h2>8. Changes and termination</h2>
  <p>We may update these terms by posting a new version on this page with a new date. Continuing to use the Service after a change means you accept it. You may stop using the Service at any time.</p>

  <h2>9. Governing law</h2>
  <p>These terms are governed by the laws of India. Disputes are subject to the jurisdiction of the competent courts in India, without affecting any mandatory consumer protection rights you have where you live.</p>

  <h2>10. Contact and grievances</h2>
  <p>Complaints about content or use of the Service, and any other questions, can be sent to our ${c.officer}${c.address ? `, ${c.address}` : ""}, at ${c.email}.</p>`;
}

function cookies(cfg) {
  const choice = (() => { try { return localStorage.getItem("consent"); } catch { return null; } })();
  return `
  <p><b>${esc(cfg.app_name)} sets no tracking, analytics or advertising cookies</b>, and no third-party cookies. We do not use any service that follows you across websites.</p>

  <h2>What we store on your device</h2>
  <table class="legal-table">
    <thead><tr><th>Name</th><th>Type</th><th>Purpose</th><th>Kept</th><th>Category</th></tr></thead>
    <tbody>
      <tr><td><code>consent</code></td><td>Local storage</td><td>Remembers your choice on this banner</td><td>Until you clear it</td><td>Strictly necessary</td></tr>
      <tr><td><code>theme</code></td><td>Local storage</td><td>Light or dark theme, saved only when you press the theme button</td><td>Until you clear it</td><td>Strictly necessary (a setting you asked for)</td></tr>
      <tr><td><code>fav</code></td><td>Local storage</td><td>Tools you starred as favourites, saved only when you press a star</td><td>Until you clear it</td><td>Strictly necessary (a setting you asked for)</td></tr>
      <tr><td><code>recent</code></td><td>Local storage</td><td>The last tools you opened, shown on the home page</td><td>Until you clear it</td><td>Preferences: only with your consent</td></tr>
      <tr><td><code>ARRAffinity</code>, <code>ARRAffinitySameSite</code></td><td>Cookie (set by Microsoft Azure)</td><td>May be set by our hosting platform to route your requests to the same server</td><td>End of browser session</td><td>Strictly necessary</td></tr>
    </tbody>
  </table>
  <p>Local storage stays on your device: it is never sent to our server. Strictly necessary items don't need consent under the ePrivacy rules. The “recent tools” list is only kept if you choose “Accept all”.</p>

  <h2>Your choice</h2>
  <p>Current choice: <b class="legal-choice">${choice === "all" ? "Accept all" : choice === "essential" ? "Essential only" : "not made yet"}</b></p>
  <div class="legal-actions">
    <button type="button" class="btn small" data-consent="all">Accept all</button>
    <button type="button" class="btn small" data-consent="essential">Essential only</button>
    <button type="button" class="btn small" data-consent="clear">Delete everything stored by this site</button>
  </div>
  <p class="muted">You can also delete site data in your browser settings at any time.</p>`;
}

const COMPONENTS = [
  ["PDF.js", "Mozilla Foundation", "Apache-2.0", "https://github.com/mozilla/pdf.js", "PDF previews and the editor"],
  ["noble-post-quantum", "Paul Miller", "MIT", "https://github.com/paulmillr/noble-post-quantum", "ML-KEM and ML-DSA in the browser"],
  ["PDFsharp", "empira Software GmbH", "MIT", "https://github.com/empira/PDFsharp", "PDF editing"],
  ["PdfPig", "UglyToad and contributors", "Apache-2.0", "https://github.com/UglyToad/PdfPig", "PDF text extraction"],
  ["PDFtoImage", "David Sungaila", "MIT", "https://github.com/sungaila/PDFtoImage", "PDF rendering"],
  ["PDFium", "The PDFium Authors (Google)", "BSD-3-Clause / Apache-2.0", "https://pdfium.googlesource.com/pdfium/", "PDF rendering engine"],
  ["SkiaSharp", "Microsoft / .NET Foundation", "MIT", "https://github.com/mono/SkiaSharp", "Image processing"],
  ["Tesseract OCR and .NET wrapper", "Google, Charles Weld and contributors", "Apache-2.0", "https://github.com/charlesw/tesseract", "Text recognition"],
  ["Tabula", "BobLd and contributors", "MIT", "https://github.com/BobLd/tabula-sharp", "Table extraction"],
  ["Open XML SDK", "Microsoft / .NET Foundation", "MIT", "https://github.com/dotnet/Open-XML-SDK", "Word and PowerPoint files"],
  ["ClosedXML", "ClosedXML contributors", "MIT", "https://github.com/ClosedXML/ClosedXML", "Excel files"],
  ["BitMiracle LibTiff.Net", "Bit Miracle", "BSD-3-Clause", "https://github.com/BitMiracle/libtiff.net", "TIFF images"],
  ["ZXing.Net", "Michael Jahn and contributors", "Apache-2.0", "https://github.com/micjahn/ZXing.Net", "QR codes and barcodes"],
  ["Markdig", "Alexandre Mutel", "BSD-2-Clause", "https://github.com/xoofx/markdig", "Markdown to HTML"],
  ["Liberation Fonts", "Red Hat, Inc.", "SIL Open Font License 1.1", "https://github.com/liberationfonts/liberation-fonts", "Fonts for added and edited text"],
  [".NET and ASP.NET Core", "Microsoft / .NET Foundation", "MIT", "https://github.com/dotnet", "Runtime and web server"],
];

function licenses() {
  return `
  <p>Anysol Tools is built with the following open-source software. We are grateful to their authors. Each is used under its licence; the full licence texts are included with the application (<a href="/vendor/pdfjs/LICENSE" target="_blank">PDF.js</a>, <a href="/vendor/noble/LICENSE" target="_blank">noble-post-quantum</a>, and the other packages in their distributions). Copyright notices remain with their owners.</p>
  <table class="legal-table">
    <thead><tr><th>Component</th><th>Author</th><th>Licence</th><th>Used for</th></tr></thead>
    <tbody>${COMPONENTS.map(([n, a, l, u, f]) => `<tr><td><a href="${u}" rel="noopener" target="_blank">${esc(n)}</a></td><td>${esc(a)}</td><td>${esc(l)}</td><td>${esc(f)}</td></tr>`).join("")}</tbody>
  </table>
  <p class="muted">The software is provided by its authors “as is”, without warranty of any kind.</p>`;
}

export function render(page, cfg, host, onConsent) {
  const body = { privacy, terms, cookies, licenses }[page](cfg);
  host.innerHTML = `
    <article class="legal">
      <a href="#/" class="back">← All tools</a>
      <h1>${PAGES[page]}</h1>
      <p class="muted">Last updated: ${UPDATED}</p>
      ${body}
      <nav class="legal-nav" aria-label="Legal">${Object.entries(PAGES).filter(([k]) => k !== page).map(([k, t]) => `<a href="#/${k}">${t}</a>`).join("")}</nav>
    </article>`;
  host.querySelectorAll("[data-consent]").forEach((b) => b.addEventListener("click", () => {
    onConsent(b.dataset.consent);
    render(page, cfg, host, onConsent);
  }));
}
