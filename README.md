# DXF Viewer

**View, compare and mark up DXF and PDF/A drawing sheets in the browser, and package DXF drawings into archival PDF/A-3.**

DXF Viewer is a local web application for design review meetings:
- Drop a project's sheets in and open them with AutoCAD-level fidelity.
- See exactly which objects changed between two versions.
- Overlay disciplines, measure and leave notes. The original files never change.

You can run it from source with a single script, or as a single Windows `.exe`.

[![Download for Windows](https://img.shields.io/github/v/release/omersahin3/dxf-viewer?label=download&logo=windows&color=2ea043)](https://github.com/omersahin3/dxf-viewer/releases/latest)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![Angular 22](https://img.shields.io/badge/Angular-22-DD0031)
![SQLite](https://img.shields.io/badge/SQLite-003B57)
![Windows](https://img.shields.io/badge/desktop-Windows%20exe-0078D4)

> The interface is in English and Turkish: switch with **TR / EN** in the top bar. It starts in your browser's language,
> and in Turkish the app is called **DXF Görüntüleyici**. The screenshots show the Turkish interface with synthetic
> sample sheets that the test suite generates, not real project data.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/readme/hero-dark.png">
  <img alt="Viewer: a flat plan with a revision cloud, an arrow and a rectangle markup, and the notes panel" src="assets/readme/hero-light.png">
</picture>

## Download

**[⬇ Download dxf-viewer.exe](https://github.com/omersahin3/dxf-viewer/releases/latest/download/dxf-viewer.exe)**:
Windows 10 or 11, 64-bit, about 52 MB. Nothing to install, and no .NET or Node.js needed.

1. Download the file and double-click it. The app opens in its own window; closing the window stops it.
2. The exe is not code-signed, so Windows SmartScreen may say *"Windows protected your PC"* the first time. Choose
   **More info → Run anyway**. The SHA-256 checksum of the file is on the
   [release page](https://github.com/omersahin3/dxf-viewer/releases/latest) if you want to check your download.
3. Two sample projects with synthetic sheets are included, so you can try the viewer, version comparison and notes
   right away. Create a project and drag your own DXF or PDF sheets into it.

Your data stays on your computer, in `%LOCALAPPDATA%\dxf-viewer`. To remove the app, delete the exe and that folder.

## Contents

- [Download](#download)
- [Highlights](#highlights)
- [Projects and versions](#projects-and-versions)
- [The viewer](#the-viewer)
- [Version comparison](#version-comparison)
- [Markup and notes](#markup-and-notes)
- [PDF/A-3 packager](#pdfa-3-packager)
- [Getting started](#getting-started)
- [Desktop package (single exe)](#desktop-package-single-exe)
- [Configuration](#configuration)
- [Architecture](#architecture)
- [Development](#development)
- [Background](#background)

## Highlights

- **Faithful DXF rendering.** Supports blocks, dimensions, hatches and gradients, complex linetypes, lineweights,
  transparency, true color, SHX fonts and MTEXT formatting. Also draws AutoCAD tables, pasted Excel (OLE) objects, ACIS
  regions and solids, draw order and paper space layouts.
- **Object-level version comparison.** Added, deleted and changed objects are matched by their AutoCAD handles, and
  you can step through the change areas one by one.
- **Markup and notes.** Revision clouds, arrows, rectangles, freehand, text, dimensions and more. Notes are stored
  separately, so the drawing file is never modified.
- **Discipline overlay.** The architectural, structural, electrical and mechanical sheets of a project can be shown on
  top of each other, each in its own color.
- **Measurement.** Distance and area, with object snap to endpoints, midpoints, centers and intersections.
- **PDF/A-3 with an embedded DXF.** A PDF that carries its DXF opens as that DXF. A packager that runs entirely in the
  browser creates such files.
- **Large drawings.** A streaming parser, background preparation and a compressed on-disk cache let drawings over
  100 MB with hundreds of layers open in seconds.
- **Single exe.** The target machine needs neither .NET nor Node.js.
- **English and Turkish.** The interface, the packager, and the error and warning messages from the server follow the
  language you choose.

## Projects and versions

![Projects page with the packager card and two projects](assets/readme/projects.png)

Create a project, then drag DXF or PDF sheets onto its page. You can drop several files at once, up to 2 GB each.

- **Discipline** comes from the file name prefix. Any other prefix is filed as *Diğer* (Other).

  | Prefix | Discipline |
  |---|---|
  | `MIM-` | Architectural (Mimari Proje) |
  | `VAZ-` | Site plan (Vaziyet Planı) |
  | `STA-` | Structural (Statik Proje) |
  | `ELK-` | Electrical (Elektrik Projesi) |
  | `MEK-` | Mechanical (Mekanik Tesisat Projesi) |
  | `APL-` | Setting-out sketch (Aplikasyon Krokisi) |

- **New versions.** Add a suffix such as `-R1`, `-R2`, `-Revize`, `_rev2` or `(Revize)` to the file name, for example
  `MIM-01.pdf` → `MIM-01-R1.pdf`. The earlier version is kept and appears under *Eski sürümleri göster* (show old
  versions).
- **PDF with an embedded DXF.** If a PDF contains exactly one DXF, the DXF is extracted and the sheet opens as a
  drawing. Otherwise the file is shown as a PDF, and the upload says why. Broken DXF files and other file types are
  rejected.
- **File list.** Files are listed newest first. **Karşılaştır** (Compare) next to a sheet compares its last two
  versions in one click.

![Project page: drop zone and the list of sheets with versions](assets/readme/project.png)

## The viewer

The **toolbar** contains:
- DXF/PDF switch and pan.
- **Distance** and **area** measurement.
- **Info**: properties of the clicked object, such as its type, block, layer, color, linetype, lineweight,
  transparency, length, area and AutoCAD handle. The object is picked on the server against the full drawing.
- **Markup** tools.
- Object **snap**, which F3 turns on and off.
- Zoom and fit, the lineweight toggle, the comparison picker and full screen.

The **side panel** holds:
- disciplines to overlay,
- the sheet list,
- layers,
- notes.

Older versions open from the version picker under the file name.

| Lines and colors | Hatches and fills | Blocks, dimensions and tables |
|---|---|---|
| ![Linetypes, lineweights, polyline widths, the ACI palette and transparency](assets/readme/render-lines.png) | ![Hatch patterns, islands, gradients, WIPEOUT and draw order](assets/readme/render-fills.png) | ![Blocks, dimensions, arc length and jogged radius dimensions, leaders, ACAD_TABLE and an OLE table](assets/readme/render-blocks.png) |

<details>
<summary><b>What the renderer supports</b></summary>

| Area | Support |
|---|---|
| Geometry | Lines, arcs, circles, ellipses, polylines with bulges and widths (constant or per-vertex, tapering along arcs), SPLINE, SOLID, WIPEOUT |
| Blocks | INSERT: rotated, mirrored, scaled, nested and arrays. Attributes (ATTRIB), with layer 0 and BYBLOCK inheritance |
| Dimensions and leaders | DIMENSION, including arc length and jogged radius. LEADER, with the dimension style's arrow size and block. MULTILEADER |
| Hatches | Solid fill, and PAT pattern families with dashes and dots, clipped to the boundary with islands left empty. AutoCAD's nine gradients. A pattern too dense on screen is drawn as a translucent fill, as AutoCAD shows it from afar |
| Text | TrueType family mapping, with misspelled family names corrected. AutoCAD SHX fonts. Width factor, backward and upside-down text. MTEXT paragraphs (alignment, indents, tab stops), inline format codes (`\H`, `\W`, `\f`, `\C`, `\L`, `\O`, `\K`, `\Q`, `\T`, `\A`), stacked fractions (`\S`) and true color (`\c`) |
| Styling | 256-color ACI palette and 24-bit true color. Transparency per entity, layer and block. Linetypes, including complex ones with shapes and text, with `$LTSCALE`. Lineweights, following `$LWDISPLAY` and switchable with **Kalınlık** |
| Special objects | AutoCAD tables (ACAD_TABLE). Pasted Excel tables (OLE2FRAME), drawn from their embedded preview on a white background as in AutoCAD. REGION, 3DSOLID and BODY edges, from binary ACIS (2013 and later) or encoded SAT text (2000–2010) |
| Draw order | SORTENTSTABLE: a later fill covers what lies beneath it, while batched drawing is kept for objects that do not overlap |
| Layouts | Model and layout tabs. Viewports show the model scaled, rotated and clipped to a rectangle or polygon, with layers frozen per viewport and `$PSLTSCALE`. In layouts, measurement works in paper units |
| Encodings | Turkish code page (`ANSI_1254`) in pre-2007 files, and `\U+XXXX` escapes |
| PDF | PDF sheets are shown page by page, with notes per page. A PDF with an embedded DXF can switch between the DXF and PDF views |

</details>

## Version comparison

![Comparison of two versions of a flat plan: changed room names, a moved wall, a deleted wardrobe and an added balcony](assets/readme/compare.png)

- **Choosing what to compare.** Pick any other DXF in the project from the **Karşılaştır** list, or use the button in
  the file list to compare a sheet with its previous version.
- **Matching objects.** Objects are matched by their AutoCAD handles and shown as:
  - **added** (green),
  - **deleted** (red, dashed),
  - **changed** (orange).

  In a changed block, only the part that differs is highlighted. Small drifts caused by re-saving the file are
  tolerated.
- **Small text.** Changed text too small to read gets its block painted, so a change such as a new project name stands
  out even when zoomed out.
- **The diff panel** counts each kind of change, turns each kind on and off, and steps through the change areas.

## Markup and notes

- **Tools.** Pin note, line, polyline, rectangle, circle, revision cloud, arrow, freehand, text, dimension and object
  highlight, in any color.
- **Following up.** A note can get a response (*Açıklama yaz*), and it can be resolved or reopened. Notes left on
  earlier versions stay visible.
- **Disciplines.** When disciplines are overlaid, a new note belongs to the selected discipline.
- **Storage.** Notes are stored in the database. The DXF and PDF files are never modified; their SHA-256 is recorded at
  upload.

## PDF/A-3 packager

![The DXF to PDF/A-3 packager](assets/readme/packager.png)

The packager is a standalone page at `/tools/dxf-pdfa.html`. It opens in a new tab from the card on the home page.
- Everything runs in the browser, so the files never leave the computer.
- It needs no server and no internet connection.

**Paketle (Package)** converts DXF files to PDF/A-3b:
- The DXF is embedded losslessly, as an associated source file.
- The drawing is printed sheet by sheet or on a single page, fitted to the paper or at true scale.
- DXF layers become PDF layers.
- After each PDF is written, the DXF is extracted from it again and compared with the original by SHA-256.
- Several files can be downloaded together as a ZIP.

**Kontrol et (Check)** verifies that the DXF inside a PDF is byte-for-byte identical to an original. It also shows the
drawing differences between two DXF files.

PDFs made from real architectural projects, with up to 103 MB of DXF, passed veraPDF as PDF/A-3b. The viewer then
opened them from their embedded DXF.

The printed page is a simplified rendering: text uses the packager's own stroke font, and OLE objects are not printed.
This does not affect the viewer, which always opens the original embedded DXF.

## Getting started

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download) (LTS) and a supported [Node.js](https://nodejs.org)
LTS release: 22.22.3+, 24.15+ or 26 (the range Angular 22.3 accepts; developed with Node 24).

```powershell
git clone https://github.com/omersahin3/dxf-viewer.git
cd dxf-viewer
powershell -ExecutionPolicy Bypass -File .\start.ps1
```

`start.ps1` builds the UI and starts the app at **http://localhost:5080**. On the first run it creates an empty SQLite
database in `backend/src/DxfViewer.Api/data/viewer`. Two options are available:
- `-SkipUiBuild` reuses the last UI build.
- `-Reset` deletes `data/viewer` and starts from scratch.

| URL | |
|---|---|
| http://localhost:5080 | The app |
| http://localhost:5080/api/health | Health check |
| http://localhost:5080/tools/dxf-pdfa.html | PDF/A-3 packager |

**Security model.** The app is meant to run on your own computer and is not designed to be shared over a network.
- **No login.** Notes and uploads are recorded under the Windows user name; `Viewer:UserName` overrides it.
- **Localhost only.** The app answers only requests addressed to `localhost`.
- **Request header.** Every API request that changes data must carry the `X-Dxf-Viewer` header, which the UI adds. This
  means another website cannot upload or delete through your browser.

## Desktop package (single exe)

A single-file build for Windows machines that have neither .NET nor Node.js installed. A ready-made build is on the
[Releases](https://github.com/omersahin3/dxf-viewer/releases/latest) page (see [Download](#download)); to build it
yourself:

```powershell
powershell -ExecutionPolicy Bypass -File .\package.ps1                            # → dist\dxf-viewer.exe
powershell -ExecutionPolicy Bypass -File .\package.ps1 -SampleData <archive.zip>  # with sample data embedded
```

- **Starting.** Double-clicking `dxf-viewer.exe` opens no console. The app runs at **http://localhost:5180** in its own
  window without an address bar, in Edge app mode or in Chrome if Edge is missing. Closing the window stops the app.
  - If neither browser is installed, the default browser opens and a message box offers to stop the app.
  - Starting the exe again while it is running only opens a new window.
- **Contents.** The UI, the settings and the .NET runtime are all inside the exe.
- **Data.** Everything is kept in `%LOCALAPPDATA%\dxf-viewer`:
  - `viewer.db`: the database,
  - `files`: uploaded files,
  - `cache`: the drawing cache,
  - `browser`: the window's browser profile,
  - `dxf-viewer.log`: the server log.

  The `DXF_VIEWER_DATA` environment variable points the app to a different folder. To start over, close the app and
  delete `viewer.db*`, `files` and `cache`.
- **Sample data.** `-SampleData` embeds an archive that holds `viewer.db` and `files/…`.
  - The archive is unpacked on first start, and again whenever an exe with different sample data starts.
  - Existing data is never deleted; it is moved to a `backup-<date>` folder.
  - The archive must be built with the same schema version as the exe.
- **Real drawings.** An exe built with real project drawings as sample data carries those drawings inside it; share
  such a build only with the people involved. The exe on the Releases page contains only synthetic sample sheets.
- **Changing the port.** If port 5180 is taken, write `{ "Urls": "http://localhost:5181" }` to
  `%LOCALAPPDATA%\dxf-viewer\settings.json`.

## Configuration

| Setting | Default | Purpose |
|---|---|---|
| `Urls` | `http://localhost:5080` (exe: `5180`) | Listening address |
| `ConnectionStrings:DxfViewer` | `Data Source=data/viewer/viewer.db` | SQLite database |
| `Storage:LocalRoot` | `data/viewer/files` | Uploaded files |
| `Storage:CacheRoot` | `data/viewer/cache` | Compressed cache of parsed drawings |
| `Storage:FontsRoot` | `data/fonts` | SHX font folder |
| `Dxf:FontAlternate` | `simplex`, `romans`, `txt` | Fallback SHX font (AutoCAD's FONTALT) |
| `Viewer:UserName` | Windows user name | Name recorded on notes and uploads |
| `Database:RecreateOnSchemaChange` | `false` (on in Development and in the exe) | Recreate the database after a schema change that cannot be applied in place |
| `Desktop:OpenBrowser` | `true` | Exe only: open the app window on start |

**Where settings come from.** Paths are relative to `backend/src/DxfViewer.Api`; in the exe they are under
`%LOCALAPPDATA%\dxf-viewer`. Settings can come from `appsettings.json`, from environment variables such as
`Storage__LocalRoot`, or from the exe's `settings.json`.

**Schema changes.** When the model gains a new column, the column is added to the existing database and the data is
kept. The database is recreated only for changes that cannot be applied that way.

### SHX fonts

AutoCAD's stroke fonts (`romans.shx`, `simplex.shx`, …) are licensed Autodesk files, so they are not shipped with the
app.
- **Adding fonts.** Copy the `.shx` files from an AutoCAD installation's `Fonts` folder into the font folder
  (`Storage:FontsRoot`; in the exe `%LOCALAPPDATA%\dxf-viewer\fonts`).
- **AutoCAD on the same computer.** The app also finds the `Fonts` and `Support` folders under
  `C:\Program Files\Autodesk\*`. The `Support` folder holds `ltypeshp.shx`, the shape file of complex linetypes.
- **Missing fonts.** If a drawing asks for a font that is not available, `Dxf:FontAlternate` is used. If no SHX font
  is available at all, text is drawn with the browser's fonts.
- **Big fonts** are not read.

## Architecture

```
backend/
  src/DxfViewer.Api/          ASP.NET Core Web API (single project); serves the Angular build from wwwroot
    Controllers/              HTTP endpoints: Projects, Files, Markups, Drawings, System (health, disciplines)
    Services/                 Business rules: projects, files, notes, drawings, file store, drawing cache, preparation queue
    Models/                   Entities (Project, ProjectFile, Markup), disciplines, request and response DTOs
    Database/                 EF Core (SQLite) context and database setup
    Dxf/                      DXF/PDF parsers, comparison, SHX fonts, sample drawings (no ASP.NET or EF dependency);
                              DxfParser is split into partial files by topic (DxfParser.Entities.cs, .Hatch.cs, .MText.cs, …)
    Hosting/                  Error handling and the desktop package
    Program.cs                Service registration and middleware
  tests/DxfViewer.Tests/      xUnit tests
frontend/                     Angular 22 (standalone components, signals, zoneless)
  src/app/pages/viewer/       Viewer: state and canvas events, toolbar, side panel cards (panels/),
                              canvas drawing (renderer, text, hatch, linetypes), snap, markup shapes and pure helpers
  public/tools/dxf-pdfa.html  Standalone DXF → PDF/A-3 packager, served as is
assets/readme/                README screenshots
```

**Request flow.** Controllers stay thin: they take the request, call a service and return the result. Business rules
live in the services. A `BusinessRuleException` becomes a 400 response and a `NotFoundException` a 404. Every error
response, including malformed JSON and missing parameters or files, has the shape `{ "message": "…", "status": … }`.

**Naming.** Classes, methods, fields, API routes and configuration keys are named in English. Comments are in Turkish.

**Languages.** The UI text is in Turkish and English. The Angular app keeps both languages side by side in typed text
tables (`core/i18n.ts`, `pages/viewer/texts.ts`), so a missing translation is a compile error. The packager page uses the
same language setting. The API writes its error and warning messages in the language of the request's
`Accept-Language` header, which the UI sends (`UiText`); without the header they are in Turkish.

| Endpoint | Purpose |
|---|---|
| `GET/POST /api/projects`, `GET/PUT/DELETE /api/projects/{id}` | Projects |
| `GET/POST /api/projects/{id}/files`, `DELETE /api/files/{id}` | Files (upload as `multipart/form-data`, field `file`) |
| `GET /api/files/{id}/content`, `…/embedded-dxf`, `…/dxf`, `…/dxf/entities`, `…/dxf/layouts/{i}`, `…/dxf/fonts`, `POST …/dxf/pick` | File content and viewer data |
| `GET /api/files/{id}/compare/{otherId}` | Object-level comparison |
| `GET /api/projects/{id}/markups`, `POST /api/files/{id}/markups`, `PATCH/DELETE /api/markups/{id}`, `PUT …/response` | Notes |
| `GET /api/disciplines` | Discipline prefixes and names |

**Large drawings.**
- DXF files are parsed as a stream.
- After upload, each drawing is prepared in the background by an in-process queue.
- The parsed drawing is stored on disk as compressed binary, so a server restart does not parse it again.
- The viewer loads detail that matches the visible area and zoom level.

**Docker.** A `Dockerfile` is included and keeps its data in the `/data` volume. It has not been verified with the
current build.

## Development

```powershell
# Backend (http://localhost:5080)
cd backend/src/DxfViewer.Api; dotnet run

# UI with live reload (http://localhost:4200; /api requests are proxied to 5080)
cd frontend; npm start

# Tests: 367 unit and integration tests (DXF/PDF parsing, embedded DXF, comparison, cache and queue,
# upload and versioning, notes, schema upgrades)
cd backend; dotnet test
```

### Code style

The rules live in the repository and are checked at build time; tools decide the formatting, not people.

- **C#.**
  - The root `.editorconfig` sets naming and style: braces required, file-scoped namespaces, `_camelCase` private
    fields, no unnecessary `using`s.
  - `backend/Directory.Build.props` turns on the recommended .NET analyzer rules and code style checks. The build must
    have no warnings.
  - [CSharpier](https://csharpier.com) formats the code. It is a local tool, listed in `backend/dotnet-tools.json`.
- **TypeScript and Angular templates.**
  - [angular-eslint](https://github.com/angular-eslint/angular-eslint) checks the recommended rules and the template
    accessibility rules (`frontend/eslint.config.js`).
  - Prettier formats the code (`frontend/.prettierrc`).
- **Exceptions.** Wherever a rule is turned off, a comment right above it explains why.

```powershell
# C#: install the tool once, then format or check
cd backend; dotnet tool restore
dotnet csharpier format .      # format
dotnet csharpier check .       # check only
dotnet build                   # analyzer and style warnings

# UI
cd frontend
npm run lint                   # angular-eslint
npm run format                 # format with Prettier
npm run format:check           # check only
```

## Background

The project started as a working prototype of three scenarios from the *Proje Dosya Yönetimi* requirements
document, which is kept outside the repository:
- project preview (EPYS-0017),
- markup (EPYS-0018),
- version comparison (EPYS-0019).

To keep it a focused local tool, the following were removed: login, the application workflow, the rule engine,
e-signature, reports and administration.
