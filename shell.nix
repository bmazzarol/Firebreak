{ pkgs ? import <nixpkgs> { } }:
pkgs.mkShell {
  name = "firebreak";
  packages = [
    pkgs.dotnet-sdk_10
    pkgs.git
  ];
}
