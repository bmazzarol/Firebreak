# Firebreak

Firebreak is a helper layer for incremental Roslyn source generators. It turns
generator pipeline failures into located diagnostics instead of `AD0001`
crashes.

Use `Result<T>` monadically inside generator stages, then emit or report at the
boundary with `AddSourceOrReport`.

For the full introduction, see the repository README and the docfx docs.
