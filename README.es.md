**macOS 13+ · Apple Silicon e Intel** — [Descargar](https://github.com/jabrailkhalil/clicknwin/actions/runs/52635496469) · [Guía en inglés](docs/macOS.md)

<div align="center">
  <img src="Source/Assets/brand.png" alt="" width="84">
  <h1>cliknwin</h1>
  <strong>Una sola aplicación para Windows 10 y 11</strong>
  <p>Instala aplicaciones, busca archivos y descubre qué ocupa espacio. Guarda tus preferencias en un perfil para tu próximo PC.</p>
  <p>Windows 11 x64 · Windows 10 x64 · .NET Framework 4.8 · Gratis · 6 idiomas</p>

[English](README.md) &nbsp; · &nbsp; [Русский](README.ru.md) &nbsp; · &nbsp; [Deutsch](README.de.md) &nbsp; · &nbsp; [Français](README.fr.md) &nbsp; · &nbsp; **Español** &nbsp; · &nbsp; [简体中文](README.zh-CN.md)

[**Versión preliminar para Windows con el nuevo diseño · 0.22.3 preview 1**](https://github.com/jabrailkhalil/clicknwin/actions/runs/52631762732) · [SHA-256](docs/desktop-builds.md)

Descarga **cliknwin-Windows-x64** en Artifacts. Extrae el archivo y usa el MSI o descomprime el ZIP portátil y abre `cliknwin.exe`. **Ctrl+K** abre la búsqueda de ajustes en la barra de título.

**Versión estable**

[**Descargar MSI ↓**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-setup.msi) &nbsp; · &nbsp; [**Portable ZIP ↓**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip) &nbsp; · &nbsp; [Notas de la versión](https://github.com/jabrailkhalil/clicknwin/releases/latest) &nbsp; · &nbsp; [clickn.dev](https://clickn.dev/es/clicknwin/)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/home-dark-es.png">
  <img alt="cliknwin · Una sola aplicación para Windows 10 y 11" src="docs/home-light-es.png" width="100%">
</picture>
</div>

## Compatibilidad con Windows

cliknwin [detecta la compilación de Windows](Source/Platform.cs) al iniciarse, incluso si mueves la carpeta portátil a otro equipo. La búsqueda y los perfiles muestran ajustes compatibles. Al importar, pasa el puntero sobre el número de ajustes omitidos para ver cuáles son.

| Versión | Funciones de cliknwin |
| --- | --- |
| **Windows 10 y 11** | Búsqueda de archivos, limpieza de caché, desinstalación y actualización de programas y exclusión de fuentes en el reproductor. Puedes activar la opción de abrir una ventana de búsqueda independiente al escribir en Inicio. |
| **[Windows 10](Source/FolderIcons.cs)** | Las carpetas normales, los archivos ZIP y los accesos directos del Explorador usan archivos ICO independientes. Cambiar los iconos de carpetas en todo el sistema requiere permisos de administrador. En Windows 10 también puedes usar botones pequeños en la barra de tareas y mostrar un botón por ventana. |
| **[Windows 11](Source/Catalog.cs)** | Personaliza el menú contextual del Explorador y la alineación de la barra de tareas. La opción «Finalizar tarea» de la barra está disponible desde la compilación `22621.2361`. |
| **[Compilación de Windows 11](Source/TaskbarChoices.cs)** | Botones separados para cada ventana desde la compilación `22621.2361`. Iconos pequeños en la barra de tareas desde la compilación `26100.4484`. |

Probamos **0.22.2** en Windows 11 con números de compilación reales y simulados. Falta la prueba en Windows 10. Retiramos 0.22.1 tras una alerta de Microsoft Defender sobre su ejecutable. No restaures archivos de la cuarentena.

## Primeros pasos

| Windows x64 | Elige un formato |
| --- | --- |
| [**MSI**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-setup.msi) | Añade cliknwin y el buscador a Inicio y registra el desinstalador en Windows. Usa una cuenta normal. |
| [**Portable ZIP**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip) | Extrae todo el ZIP en una carpeta con permisos de escritura y abre clicknwin.exe. Los ajustes se guardan en Data. Sin registro de instalación ni inicio automático. Conserva portable.txt junto a la aplicación. |
| [**Offline ZIP**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-offline.zip) | El archivo ampliado incluye instaladores de Click’n’Translate, Visual C++ y DirectX, además de herramientas para .NET Framework. Algunas tareas requieren conexión a internet. |
| [**Search EXE**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/ClickNWin.Search.exe) | cliknwin Search · *.pdf · *.png · *.docx |

🌐 Usa el menú del globo para seguir el idioma de Windows o elegir otro. Las traducciones nuevas están en fase beta.

### Actualizar cliknwin

Pulsa la flecha de descarga en la parte superior para elegir un modo. Por defecto, cliknwin consulta GitHub al iniciar y cada 6 horas y avisa si hay una nueva versión. El modo automático instala la actualización y vuelve a la bandeja cuando cliknwin está en la bandeja y Search está cerrado. El modo manual solo busca actualizaciones al abrir la ventana de actualización.

La versión portátil usa ZIP y la instalada usa MSI. Search se actualiza junto con cliknwin. Antes de instalar se comprueban la firma del manifiesto, la versión y el SHA-256.

> [!IMPORTANT]
> Beta con certificado autofirmado. Windows puede indicar un editor desconocido. Verifica el archivo. Si el antivirus detecta una amenaza, detente e informa del problema.
>
> [Sumas SHA-256](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/SHA256SUMS.txt) · [SHA256SUMS.txt.p7s](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/SHA256SUMS.txt.p7s) · [VerifyDownload.ps1](Source/VerifyDownload.ps1)

```powershell
.\Source\VerifyDownload.ps1 -File .\clicknwin-setup.msi
```

## 261 opciones en Store

Elige navegadores, aplicaciones de mensajería, juegos y utilidades por categoría e instálalos juntos. El catálogo indica la fuente de cada aplicación. Xynapse y Xynapse Light usan versiones independientes de GitHub.

En la versión de desarrollo, [Shifrus](https://clickn.dev/es/shifrus/) encabeza las recomendaciones de Store. Elige **Portable** y una carpeta. cliknwin verifica el ZIP de la última versión estable para Windows antes de extraerlo. La integración con Firefox es opcional.

En Inicio, Guardar ajustes guarda los ajustes de Windows compatibles en JSON. En el perfil completo puedes añadir aplicaciones. Revisa los cambios antes de aplicarlos.

![Recomendaciones de Store por categoría](docs/programs-es.png)

### Desinstalar

El catálogo compara claves concretas del Registro antes y después de instalar, sin un servicio de vigilancia permanente. Revisa los restos tras desinstalar. Se guardan copias de las claves seleccionadas antes de borrarlas.

**Prueba con PuTTY 0.85** · Windows Installer eliminó los 10 archivos y 10 claves del MSI. cliknwin verificó que no quedaba nada de esa lista. Una clave era inaccesible en la revisión ampliada.

| MSI | archivos | claves | restantes |
| :--- | ---: | ---: | ---: |
| PuTTY 0.85 x64 | 10 | 10 | 0 |

> Elige cliknwin en Desinstalar para quitar la versión MSI. Los datos se conservan por defecto. La opción envía ajustes, registros y copias de archivos a la papelera y borra definitivamente las copias de inicio del Registro. El perfil es compartido. Se mantienen los temas activos y las demás aplicaciones. Para la portátil, cierra y elimina solo su carpeta dedicada.

## FreeSpace & cliknwin Search

Compara tamaños y abre sectores del gráfico en el Explorador. Revisa la ruta antes de enviar archivos a la papelera. Busca con patrones como `*.pdf`.

### ¿Cuánto tarda una búsqueda?

| Windows 11 x64 | *.txt |
| :--- | ---: |
| cliknwin Search | **0.034 ms** |
| Windows Search (OLE DB) | 13.86 ms |

10 000 archivos, 100 resultados, mediana de 21 consultas en un PC con Windows 11. Índices listos, sin interfaz. cliknwin buscó en memoria. Windows Search incluyó SQL y OLE DB. Crear nuestro índice llevó 22,95 ms aparte.

[Repetir la prueba](Source/Checks/SearchBenchmark.ps1) · [JSON](docs/search-benchmark-0.21.0.json) · [FreeSpace / NTFS](docs/freespace-test.md)

## Distingue carpetas por color

Selecciona carpetas concretas o cambia todas. Personaliza el cursor, las flechas de los accesos directos y la barra de tareas. Crea un punto de restauración antes de cambiar los iconos del sistema.

![cliknwin · Distingue carpetas por color](docs/appearance-es.png)

- **Inicio automático** · Arrastra un acceso directo a Inicio automático. Una sola aplicación en la bandeja gestiona el reproductor, la barra y el índice. Sin inicio automático tendrás que activarlos a mano.
- **Limpieza** · Revisa la caché. Selecciona de forma explícita Descargas y Papelera. Vaciarla es irreversible. Incluso en modo portátil, los cambios de Windows y los instaladores pueden modificar el Registro.

## Transfiere tus ajustes

Exporta un perfil JSON y ábrelo en otro PC. Revisa los cambios antes de aplicarlos. También puedes cargar un perfil desde GitHub.

[Explorer + QuickLook](Source/Presets/work.json) · [Dark](Source/Presets/night.json) · [Click’n’Translate + Softbeam](Source/Presets/author.json)

## Compilar y probar

C# · WPF · .NET Framework 4.8 · Windows PowerShell 5.1 · [WiX 5](Source/Packaging)

```powershell
.\Source\build.ps1 -Destination .\bin
.\Source\Standalone\BuildSearch.ps1 -Destination .\bin
powershell.exe -STA -NoProfile -File .\Source\Checks\Verify.ps1 -Exe .\bin\cliknwin.exe
```

[Checks](Source/Checks) · [Libraries & licenses](Source/Libraries) · [W11 Cursors © Jepri Creations](https://www.deviantart.com/jepricreations) · [Softbeam](Source/Softbeam/README.md) · [GitHub Issues](https://github.com/jabrailkhalil/clicknwin/issues)

---

[clickn.dev](https://clickn.dev/es/clicknwin/) · [@jabrailkhalil](https://github.com/jabrailkhalil)
