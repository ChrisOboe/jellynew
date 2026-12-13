# Build the Jellynew plugin and its Jellyfin installation manifest from source.
# https://nixos.org/manual/nixpkgs/unstable/#dotnet
{
  description = "Preserve Jellyfin's Date Added when media files are replaced";

  inputs.nixpkgs.url = "github:NixOS/nixpkgs/nixos-unstable-small";

  outputs =
    { nixpkgs, ... }:
    let
      pkgs = nixpkgs.legacyPackages.x86_64-linux;
      project = "Jellyfin.Plugin.Jellynew";
      manifest = {
        name = "Jellynew";
        guid = "2d8fb7c3-392e-48ee-80b9-2fd315550fa2";
        version = "0.1.0.0";
        targetAbi = "12.4.0.0";
        description = "Preserves Date Added when media files are replaced.";
        owner = "ChrisOboe";
        status = "Active";
        autoUpdate = false;
        assemblies = [ "${project}.dll" ];
      };
      manifestFile = pkgs.writeText "jellynew-meta.json" (builtins.toJSON manifest);
    in
    {
      formatter.x86_64-linux = pkgs.nixfmt;

      packages.x86_64-linux.default = pkgs.buildDotnetModule {
        pname = "jellyfin-plugin-jellynew";
        inherit (manifest) version;
        src = ./.;
        projectFile = "${project}.csproj";
        nugetDeps = ./nuget-deps.json;
        dotnet-sdk = pkgs.dotnetCorePackages.sdk_10_0;
        runtimeId = "linux-x64";
        useAppHost = false;
        dontPublish = true;
        dontDotnetFixup = true;

        installPhase = ''
          runHook preInstall
          install -Dm644 "bin/Release/net10.0/linux-x64/${project}.dll" "$out/${project}.dll"
          install -Dm644 ${manifestFile} "$out/meta.json"
          runHook postInstall
        '';

        meta = {
          inherit (manifest) description;
          homepage = "https://github.com/ChrisOboe/jellynew";
          platforms = [ "x86_64-linux" ];
        };
      };
    };
}
