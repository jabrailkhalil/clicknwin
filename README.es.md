<div align="center">
  <img src="Source/Assets/brand.png" alt="" width="84">
  <h1>cliknwin 0.23.0</h1>
  <p>Instala aplicaciones, busca archivos y descubre qué ocupa espacio. Guarda tus preferencias en un perfil para tu próximo PC.</p>
  <p>macOS 13+ · Windows 11 x64 · Windows 10 x64 · Gratis · 6 idiomas</p>

[English](README.md) &nbsp; · &nbsp; [Русский](README.ru.md) &nbsp; · &nbsp; [Deutsch](README.de.md) &nbsp; · &nbsp; [Français](README.fr.md) &nbsp; · &nbsp; **Español** &nbsp; · &nbsp; [简体中文](README.zh-CN.md)

[**v0.23.0 · GitHub Releases**](https://github.com/jabrailkhalil/clicknwin/releases/tag/v0.23.0) · [Guía en inglés](docs/macOS.md) · [Compilaciones para Mac](docs/macOS-build.md) · [Instalación en Windows](docs/desktop-builds.md)

</div>

## Instalar la versión 0.23.0

**Las versiones anteriores no instalarán estos paquetes automáticamente.** Una vez publicada la versión, elige el archivo para tu sistema en **Assets** en la página de la versión.

| Sistema | Archivo |
| --- | --- |
| macOS · Apple Silicon | `cliknwin-macOS-arm64.zip` |
| macOS · Intel | `cliknwin-macOS-x86_64.zip` |
| Windows x64 · instalador | `cliknwin-setup.msi` |
| Windows x64 · portátil | `cliknwin-portable.zip` |
| Windows x64 · buscador independiente | `cliknwin.Search.exe` |

> [!IMPORTANT]
> La app para Mac tiene una firma ad hoc sin notarización de Apple. Gatekeeper puede impedir el primer inicio.
>
> Los paquetes de Windows usan un certificado Authenticode temporal y autofirmado. Windows puede indicar un editor desconocido. No instales el certificado. Si el antivirus detecta una amenaza, detén la instalación.

### macOS 13+

Cierra cliknwin con **⌘Q**, descomprime el ZIP y mueve `cliknwin.app` a **Aplicaciones** para sustituir la copia anterior.

En **Preferencias → Buscar actualizaciones**, cliknwin consulta GitHub para encontrar una versión estable más reciente para tu Mac. La comprobación al iniciar está desactivada por defecto. Si la permites, se realiza como máximo una vez al día. Puedes aplazar el aviso 24 horas u omitir una versión. La descarga e instalación son manuales.

### Windows 10 / 11 x64 · .NET Framework 4.8

**MSI** · Sal de cliknwin desde la bandeja del sistema y cierra Search. Para actualizar una instalación, ejecuta el nuevo MSI con tu cuenta habitual. El instalador añade cliknwin y Search a Inicio y registra el desinstalador.

**Portable** · Haz una copia de seguridad de `Data`, extrae todo el ZIP en otra carpeta con permisos de escritura y copia `Data` allí. Conserva `portable.txt` junto a `cliknwin.exe` y abre el ejecutable. **Ctrl+K** busca ajustes en la barra de título.

[**macOS 14+ · Aplicaciones nativas y compilación**](Source/macOS/README.md)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/home-dark-es.png">
  <img alt="cliknwin · Una sola aplicación para Windows 10 y 11" src="docs/home-light-es.png" width="100%">
</picture>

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

🌐 Usa el menú del globo para seguir el idioma de Windows o elegir otro. Las traducciones nuevas están en fase beta.

### Actualizar cliknwin

Las compilaciones de Windows de esta rama conservan el modo de actualización elegido. Si no has elegido uno, cliknwin solo consulta GitHub al abrir la ventana de actualizaciones con la flecha de descarga. Elige **Avisarme** para comprobar al iniciar y cada seis horas. Recibirás como máximo un aviso diario en la bandeja del sistema por cada versión. El modo automático también instala las actualizaciones cuando cliknwin está en la bandeja y Search está cerrado.

El actualizador requiere una lista de archivos firmada por un editor de confianza. Instala 0.23.0 manualmente siguiendo los pasos anteriores.

GitHub Actions · [macOS 52638048196](https://github.com/jabrailkhalil/clicknwin/actions/runs/52638048196) · [Windows 52638151377](https://github.com/jabrailkhalil/clicknwin/actions/runs/52638151377)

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
