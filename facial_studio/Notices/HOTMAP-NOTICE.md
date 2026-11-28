# Sky Inspector / Hotmap attribution

The original preview code is credited to the **Sky Inspector Team** (the author
identifier in the supplied Hotmap archive). The archive credits the source of
the NIF and 3D preview, including the bind-pose implementation, to **NEwModpanel**
in `location3d/VENDORED.md`. This release uses the copy supplied to the user by
the creator under GNU GPL version 3, as specified by the user. The public Nexus
download has its own distribution permissions.

- Input snapshot: `Hotmap.zip`, SHA-256
  `FDD342311509CBC3EC541F28D42FFBC11029DF753DD27F167FF1DFEB86DBBF02`.
- Adapted from `location3d/nif_preview/nif_parser.py`'s bind-table and dominant
  bone pose calculation, and the NIF widget's mesh, texture, camera and
  transparency conventions in `nif_widget.py`. Earlier in-package provenance,
  including the NIF widget's MO2 Preview NIF attribution, is documented in the
  accompanying origin notes.
- 2026-11-21: ported the bind calculations to `face_assets/ExportBindPose.cs` and
  the face rendering path to `facial_studio/App/OpenGl/` (C#, Win32 WGL,
  desktop OpenGL 3.3). Applied the later local FaceGen/HairTint experiment's
  typed material handling, model-space normals, and alpha rules. The Python/Qt
  program is neither shipped nor loaded. RaceMenu and TRI evaluation use
  Facial Studio's existing preferred-form source.
- 2026-11-23: Dance Studio 0.6.2 builds the same WGL, OpenGL material renderer
  and shaders from `facial_studio/App/OpenGl/`. Dance Studio adds independent
  stage/animation cameras, batches of pose guides, and CPU-skinned vertex
  uploads. The reused Hotmap-derived code and shader paths retain GPL-3.0.
- The port uses the GNU GPL version 3. The surrounding LDA:R source retains its
  original license notices and permissions, where applicable. See `COPYING`.

## Windows package source and dependencies

The matching Facial Studio source archive includes project files, C# and GLSL,
build instructions and source provenance. Build from that archive with
`dotnet publish facial_studio/App/FacialStudio.csproj -c Release`. The Windows
build uses the .NET Desktop Runtime and Windows's OpenGL/WGL system libraries.
There is no new downloaded OpenGL binding. Dependencies of the existing importer
and their separate notices follow.

| Package | License metadata | Exact package and corresponding source |
| --- | --- | --- |
| Nifly 1.1.0 | GPL-3.0, package LICENSE | [Package](https://www.nuget.org/packages/Nifly/1.1.0), [source at the packaged commit](https://github.com/ousnius/NiflySharp/tree/7b55e88a749fd6b6b5ca23a1c18f4b1aed207634) |
| BCnEncoder.Net 2.3.0 | MIT OR Unlicense | [Package](https://www.nuget.org/packages/BCnEncoder.Net/2.3.0), [source at the packaged commit](https://github.com/Nominom/BCnEncoder.NET/tree/74eda8a330759d81e6307f19aefc547e40687825) |
| CommunityToolkit.HighPerformance 8.4.0 | MIT | [Package](https://www.nuget.org/packages/CommunityToolkit.HighPerformance/8.4.0), [source at the packaged commit](https://github.com/CommunityToolkit/dotnet/tree/638b41dad30dffabb123a39aa38eabc7e3721371) |
| miniball-devel0 1.0.4 | Apache-2.0 | [Package](https://www.nuget.org/packages/miniball-devel0/1.0.4), [source repository declared by the package](https://github.com/SearchAThing-forks/miniball) |

GPL-3.0, MIT and Apache-2.0 can be combined on a GPL-3.0 release while retaining
each upstream notice. The pre-existing LDA:R and Dance Studio packages have
separate dependencies and distribution requirements. Keep the corresponding
source accessible wherever the Facial Studio binary is offered. The Miniball
package metadata does not identify an exact source commit.

References: [Sky Inspector](https://www.nexusmods.com/skyrimspecialedition/mods/199368?tab=description),
[GNU GPL v3](https://www.gnu.org/licenses/gpl-3.0.html),
[Skyrim NIF documentation](https://github.com/niftools/nifxml/blob/develop/nif.xml),
[Community Shaders material behavior reference](https://github.com/community-shaders/skyrim-community-shaders/blob/dev/package/Shaders/Lighting.hlsl).
