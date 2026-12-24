# Winget submission

Manifests for `redon-gfx.GlassDeck` live under `manifests/r/redon-gfx/GlassDeck/<version>/`.
To publish a new version: update PackageVersion, InstallerUrl and InstallerSha256, then open a PR to https://github.com/microsoft/winget-pkgs copying the version folder to `manifests/r/redon-gfx/GlassDeck/<version>/` there. Users then install with:

    winget install redon-gfx.GlassDeck
