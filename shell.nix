{ pkgs ? import <nixpkgs> { } }:
pkgs.mkShell {
  name = "firebreak";
  packages = [
    pkgs.dotnet-sdk
    pkgs.git
  ];
}
