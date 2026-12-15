# Cómo publicar una versión nueva

Las copias instaladas de Paster consultan `https://api.github.com/repos/<owner>/<repo>/releases/latest`
cada 6 horas. Si la versión es mayor que la suya, avisan al usuario (o se actualizan solas si
eligió *Instalar automáticamente*). Ejecutan `PasterSetup-x.y.z.exe /update`, que cierra Paster,
reemplaza los archivos y lo vuelve a abrir.

## Configuración (una sola vez)

1. Crea un repositorio **público** en GitHub (por ejemplo `paster`) y súbelo:
   ```powershell
   git remote add origin https://github.com/<tu-usuario>/paster.git
   git push -u origin main
   ```
   El repositorio debe ser público para que las copias instaladas puedan leer las *Releases*
   sin credenciales.
2. Nada más: el workflow usa automáticamente `github.repository` como origen de las
   actualizaciones. Para compilar en local con actualizaciones activadas:
   `./build/build.ps1 -UpdateRepository "<tu-usuario>/paster"`, o rellena
   `<UpdateRepository>` en `Directory.Build.props`.

> Importante: la versión 1.4.0 que se instale **antes** de tener el repositorio configurado no
> sabrá dónde buscar actualizaciones. Publica la primera versión desde GitHub Actions (o
> compílala con `-UpdateRepository`) para que las siguientes lleguen solas.

## Cada versión

1. Añade una sección al principio de `CHANGELOG.md`:
   ```markdown
   ## [1.4.1] - 2027-01-10
   ### Fixed
   - …
   ```
   Ese texto aparece en la ventana "Hay una nueva versión" de la app.
2. Cambia `<Version>` en `Directory.Build.props`.
3. Si añadiste textos a la interfaz, tradúcelos en `PASTER/Lang/*.json` y comprueba:
   `./build/check-translations.ps1`
4. Haz commit, crea la etiqueta y súbela:
   ```powershell
   git commit -am "Release 1.4.1"
   git tag v1.4.1
   git push origin main --tags
   ```
5. GitHub Actions compila, firma (si hay certificado) y publica la *Release* con
   `PasterSetup-1.4.1.exe` y su `.sha256`. En unas horas, todas las copias instaladas lo
   ofrecerán.

Las etiquetas con guion (`v1.5.0-beta.1`) se publican como *pre-release* y el actualizador
**no** las ofrece (usa `releases/latest`), así que sirven para probar.

## Versionado

`MAJOR.MINOR.PATCH`: PATCH para correcciones, MINOR para funciones nuevas y MAJOR para
cambios que rompan la configuración guardada.
