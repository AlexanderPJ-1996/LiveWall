# Etapas del Proyecto LiveWall

## Etapa 1: Arquitectura Base
- [x] Estructura de proyecto .NET
- [x] Sistema de logging básico
- [x] Manejo de configuración (INI/JSON)

## Etapa 2: Configuración Persistente
- [x] Lectura/Escritura de config.ini
- [x] Modelo de datos AppConfig
- [x] Soporte para valores por defecto

## Etapa 3: Gestión de Procesos
- [x] Wrapper para ejecutar mpv/weebp
- [x] Comunicación con mpv vía named pipes
- [x] Manejo seguro de procesos hijos

## Etapa 4: Servicio de Wallpaper
- [x] Integración con mpv para videos
- [x] Soporte para GIFs/WebP
- [x] Implementación de IWallpaperService

## Etapa 5: Integración con Escritorio
- [x] Reparenting a WorkerW (detrás de íconos)
- [x] Posicionamiento correcto en multi-monitor
- [x] Manejo de resoluciones/escalado

## Etapa 6: Auto-Pausa
- [x] Detección de ventanas fullscreen
- [x] Pausa/reanudación automática
- [x] Configuración activa/desactiva

## Etapa 7: Interacción con Ratón
- [x] Envío de eventos de mouse al wallpaper
- [x] Modo YouTube forzado/opcional
- [x] Compatibilidad con WebView2

## Etapa 8: WebView2 Nativo
- [x] Host nativo para contenido web
- [x] Soporte para YouTube embebido
- [x] Integración con workerW

## Etapa 9: Gestión de Playlists
- [x] Parser de archivos .edl
- [x] Modos loop/shuffle
- [x] PlaylistManager funcional

## Etapa 10 LiveWall
- [x] Creación/eliminación de shortcuts
- [x] Sincronización con configuración
- [x] Restauración de último wallpaper

## Etapa 11: Interfaz Gráfica WPF
- [x] Ventana principal con estilo moderno
- [x] Controles básicos (explorar/aplicar/reset)
- [x] Binding con ViewModel

## Etapa 12: Actualizador Automático
- [x] Verificación de nuevas versiones (GitHub API)
- [x] Comparación de versiones semánticas
- [x] Descarga/ejecución del instalador
- [x] Notificaciones de actualización

## Etapa 13: Mejoras Avanzadas
- [x] Editor visual de configuración (Views/Settings + SettingsVM)
- [x] Previsualización de wallpapers (Views/Preview con MediaElement + WebView2)
- [x] Soporte para más formatos (m2ts, ogv, mpg, mpeg, vob, 3gp, webp, apng, imágenes)
- [x] Temas personalizados (WPF-UI ThemesDictionary, modo oscuro; acrílico configurable)

## Etapa 14: Documentación y Testing
- [x] Guía de usuario (README.md)
- [x] Documentación técnica (docs/Tecnica.md)
- [x] Pruebas unitarias (LiveWall.Core.Tests: 25 pruebas xUnit, todas en verde)
- [x] Empaquetado final (script publish.ps1 + perfil de publicación)

## Estado actual (dic 2026)
- [x] Etapas 1–14, eliminación de weebp/LiteWebview, build limpio y 25 tests.
- [ ] Cerrar errores de compilación del fix WebView2 (`IsDesktopShellWindow`,
      `PostThreadMessage`, cast `int→uint`).
- [ ] Verificar fix de corrupción de Explorer con mp4 (aplicar/reestablecer).
- [ ] Reproducción de YouTube/web (normalización + autoplay).
- [ ] Releases para el auto-actualizador.
- [ ] Multi-monitor (WorkerW por pantalla).