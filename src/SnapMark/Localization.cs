global using static SnapMark.Languages;
using System;
using System.ComponentModel;
using System.Windows;

namespace SnapMark;

public static class Languages
{
    public static Translations Tr { get; } = new();

    public static void Select(string language)
    {
        if (language is not ("en" or "es") || App.Settings.Language == language) return;
        App.Settings.Language = language;
        App.Settings.Save();
        Tr.Refresh();
        App.Current.UpdateTrayText();
    }

    // Window callbacks are detached on close. Editors keep their document and undo state.
    internal static void OnChange(Window window, Action refresh)
    {
        void Changed(object? sender, PropertyChangedEventArgs args) => refresh();
        Tr.PropertyChanged += Changed;
        window.Closed += (_, _) => Tr.PropertyChanged -= Changed;
    }
}

public sealed class Translations : INotifyPropertyChanged
{
    public bool English => !Spanish;
    public bool Spanish => App.Settings.Language == "es";
    public event PropertyChangedEventHandler? PropertyChanged;
    internal void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));

    public string Preset(string name) => !Spanish ? name : name switch
    {
        "Ocean" => "Océano", "Sunset" => "Atardecer", "Mint" => "Menta",
        "Lavender" => "Lavanda", "Graphite" => "Grafito", "Snow" => "Nieve",
        "Peach" => "Melocotón", "Citrus" => "Cítricos", "Lagoon" => "Laguna",
        "Berry" => "Frutos rojos", "Forest" => "Bosque", "Midnight" => "Medianoche",
        "Rose Gold" => "Oro rosa", "Sky" => "Cielo", "Flamingo" => "Flamenco",
        "Nebula" => "Nebulosa", "Sand" => "Arena", "Ice" => "Hielo", "Ember" => "Brasa",
        "Cotton Candy" => "Algodón de azúcar", "Emerald Night" => "Noche esmeralda",
        "Steel" => "Acero", _ => name,
    };

    public string Language => Spanish ? "Idioma" : "Language";
    public string About => Spanish ? "Acerca de SnapMark" : "About SnapMark";
    public string AboutDescription => Spanish
        ? "Captura la pantalla, añade anotaciones y edita imágenes en Windows. Tus imágenes se procesan en este equipo."
        : "Capture your screen, annotate screenshots and edit images on Windows. Your images are processed on this PC.";
    public string ReleaseNotesLink => Spanish ? "Ver novedades en GitHub" : "View release notes on GitHub";
    public string BrowserError => Spanish ? "No se pudo abrir el navegador." : "Couldn't open the browser.";
    public string Updates => Spanish ? "Actualizaciones" : "Updates";
    public string ViewChanges => Spanish ? "Ver cambios" : "View changes";
    public string WhatsNew => Spanish ? "Novedades" : "What's new";
    public string CheckUpdates => Spanish ? "Buscar actualizaciones" : "Check for updates";
    public string AutoUpdates => Spanish ? "Buscar actualizaciones automáticamente" : "Check for updates automatically";
    public string UpdateAvailable => Spanish ? "Versión disponible" : "Version available";
    public string UpdateNotice => Spanish ? "Hay una nueva versión. Haz clic para ver las novedades." : "An update is available. Click to see what's new.";
    public string Checking => Spanish ? "Buscando actualizaciones…" : "Checking for updates…";
    public string CheckError => Spanish ? "No se pudo comprobar la versión. Inténtalo más tarde." : "Couldn't check for updates. Please try again later.";
    public string NotChecked => Spanish ? "Todavía no se ha comprobado si hay actualizaciones." : "No update check yet.";
    public string LastCheck => Spanish ? "Última consulta" : "Last checked";
    public string Current => Spanish ? "Estás al día" : "You're up to date";
    public string Skipped => Spanish ? "Versión omitida" : "Skipped version";
    public string Skip => Spanish ? "Omitir esta versión" : "Skip this version";
    public string Update => Spanish ? "Actualizar" : "Update";
    public string DownloadInstall => Spanish ? "Descargar e instalar" : "Download and install";
    public string RestartHint => Spanish ? "SnapMark se reiniciará al terminar la descarga." : "SnapMark will restart when the download finishes.";
    public string Downloading => Spanish ? "Descargando la actualización…" : "Downloading update…";
    public string Install => Spanish ? "Instalar y reiniciar" : "Install and restart";
    public string Installing => Spanish ? "Instalando…" : "Installing…";
    public string InstallHint => Spanish ? "Verificando la descarga. SnapMark se reiniciará para actualizarse." : "Verifying the download. SnapMark will restart to update.";
    public string CloseWork => Spanish ? "Guarda tu trabajo y cierra las capturas, las imágenes fijadas y el editor de texto antes de instalar." : "Save your work and close captures, pinned images and the text editor before installing.";
    public string DownloadError => Spanish ? "No se pudo descargar o verificar la actualización. Vuelve a intentarlo." : "Couldn't download or verify the update. Please try again.";
    public string InstallError => Spanish ? "No se pudo iniciar la instalación. Vuelve a descargar la actualización." : "Couldn't start setup. Please download the update again.";
    public string Settings => Spanish ? "Ajustes" : "Settings";
    public string CaptureShortcut => Spanish ? "Atajo de captura" : "Capture shortcut";
    public string ShortcutHint => Spanish ? "Púlsalo en cualquier momento para iniciar una captura." : "Press it anywhere to start a capture.";
    public string Reset => Spanish ? "Restablecer" : "Reset";
    public string Change => Spanish ? "Cambiar" : "Change";
    public string RepeatLastRegion => Spanish ? "Repetir última zona" : "Repeat last region";
    public string RepeatHint => Spanish ? "Captura la misma zona sin tener que seleccionarla de nuevo." : "Captures exactly the same area as last time, with no selection.";
    public string DefaultTextSize => Spanish ? "Tamaño de texto predeterminado" : "Default text size";
    public string AfterCapturing => Spanish ? "Después de capturar" : "After capturing";
    public string OpenTheEditor => Spanish ? "Abrir el editor" : "Open the editor";
    public string QuickCardOption => Spanish ? "Copiar al portapapeles y mostrar acciones rápidas" : "Copy to clipboard and show a quick card (Edit · Save · Pin)";
    public string KeepHistory => Spanish ? "Guardar las últimas 30 capturas en este equipo" : "Keep a history of the last 30 captures (stored on this PC)";
    public string DelayHint => Spanish ? "El temporizador (3, 5 o 10 s) está en el menú de la bandeja." : "Delayed capture (3 / 5 / 10 s) is in the tray menu.";
    public string StartSnapMarkWithWindows => Spanish ? "Iniciar SnapMark con Windows" : "Start SnapMark with Windows";
    public string Close => Spanish ? "Cerrar" : "Close";
    public string HookError => Spanish ? "No se pudo activar el atajo de teclado. Usa el icono de la bandeja para capturar." : "Keyboard shortcuts are unavailable. Use the tray icon to capture.";
    public string PressTheNewShortcut => Spanish ? "Pulsa el nuevo atajo…" : "Press the new shortcut…";
    public string Cancel => Spanish ? "Cancelar" : "Cancel";
    public string ShortcutExample => Spanish ? "Usa una combinación como Ctrl + Impr Pant o Ctrl + Mayús + S. Pulsa Esc para cancelar." : "Use a combination such as Ctrl + Print Screen or Ctrl + Shift + S. Esc cancels.";
    public string RestoredTheDefaultShortcut => Spanish ? "Se ha restablecido el atajo predeterminado." : "Restored the default shortcut.";
    public string CouldNotChangeStartupSetting => Spanish ? "No se pudo cambiar el inicio automático: " : "Could not change startup setting: ";
    public string HomeSubtitle => Spanish ? "Captura la pantalla, edita una imagen o convierte texto en una imagen." : "Capture your screen, edit an image or turn text into an image.";
    public string DropAnImageHere => Spanish ? "Arrastra una imagen aquí" : "Drop an image here";
    public string ClickToBrowse => Spanish ? "Haz clic para buscar una imagen" : "Click to browse";
    public string NewCapture => Spanish ? "Nueva captura" : "New capture";
    public string OpenImage => Spanish ? "Abrir imagen…" : "Open image…";
    public string PasteImage => Spanish ? "Pegar imagen" : "Paste image";
    public string BeautifyText => Spanish ? "Diseñar texto" : "Beautify text";
    public string RecentCaptures => Spanish ? "Capturas recientes" : "Recent captures";
    public string History => Spanish ? "Historial" : "History";
    public string OpenSnapMark => Spanish ? "Abrir SnapMark" : "Open SnapMark";
    public string PasteFromClipboard => Spanish ? "Pegar del portapapeles" : "Paste from clipboard";
    public string BeautifyTextLabel => Spanish ? "Diseñar texto…" : "Beautify text…";
    public string Capture => Spanish ? "Capturar" : "Capture";
    public string HistoryLabel => Spanish ? "Historial…" : "History…";
    public string SettingsLabel => Spanish ? "Ajustes…" : "Settings…";
    public string Exit => Spanish ? "Salir" : "Exit";
    public string CaptureWithDelay => Spanish ? "Captura con temporizador" : "Capture with delay";
    public string OpenFolder => Spanish ? "Abrir carpeta" : "Open folder";
    public string ClearAll => Spanish ? "Borrar todo" : "Clear all";
    public string ConfirmClearHistory => Spanish ? "¿Quieres borrar todas las capturas del historial?" : "Delete all captures from the history?";
    public string NoCapturesYet => Spanish ? "Aún no hay capturas." : "No captures yet.";
    public string HistoryDisabled => Spanish ? "El historial está desactivado en Ajustes." : "History is turned off (Settings).";
    public string OpenInEditor => Spanish ? "Abrir en el editor" : "Open in editor";
    public string Delete => Spanish ? "Eliminar" : "Delete";
    public string OpenImageLabel => Spanish ? "Abrir imagen" : "Open image";
    public string ShortcutError => Spanish ? "No se pudo registrar el atajo de teclado. Usa el icono de la bandeja para capturar." : "Could not register the keyboard shortcut. Use the tray icon to capture.";
    public string ClipboardReadError => Spanish ? "SnapMark no ha podido leer ninguna imagen ni texto del portapapeles." : "SnapMark could not read an image or text from the clipboard.";
    public string SaveCapture => Spanish ? "Guardar captura" : "Save capture";
    public string PrintScreen => Spanish ? "Impr Pant" : "Print Screen";
    public string PageUp => Spanish ? "Re Pág" : "Page Up";
    public string PageDown => Spanish ? "Av Pág" : "Page Down";
    public string ScrollLock => Spanish ? "Bloq Despl" : "Scroll Lock";
    public string Pause => Spanish ? "Pausa" : "Pause";
    public string Shift => Spanish ? "Mayús" : "Shift";
    public string SnapMarkCapture => Spanish ? "Captura de SnapMark" : "SnapMark capture";
    public string CancelEsc => Spanish ? "Cancelar  (Esc)" : "Cancel  (Esc)";
    public string CaptureEnter => Spanish ? "Capturar  (Intro)" : "Capture  (Enter)";
    public string CopyCaptureCtrlC => Spanish ? "Copiar al portapapeles sin abrir el editor  (Ctrl+C)" : "Copy to clipboard without opening the editor  (Ctrl+C)";
    public string AdjustCaptureHint => Spanish ? "Arrastra para ajustar   ·   Flechas para mover   ·   Ctrl + flechas para redimensionar   ·   Intro para capturar   ·   Ctrl + C para copiar   ·   Esc para volver a seleccionar" : "Drag handles to adjust   ·   Arrows move   ·   Ctrl + Arrows resize   ·   Enter to capture   ·   Ctrl + C to copy   ·   Esc to reselect";
    public string SelectCaptureHint => Spanish ? "Arrastra para seleccionar   ·   Haz clic en una ventana o pantalla   ·   Mayús para medir   ·   C para copiar el color   ·   Esc para cancelar" : "Drag to select   ·   Click a window or screen   ·   Shift: measure   ·   C: copy color   ·   Esc to cancel";
    public string Capturing => Spanish ? "Capturando…" : "Capturing…";
    public string SnapMarkPin => Spanish ? "Captura fijada" : "SnapMark pin";
    public string Copy => Spanish ? "Copiar" : "Copy";
    public string SaveAs => Spanish ? "Guardar como…" : "Save as…";
    public string Edit => Spanish ? "Editar" : "Edit";
    public string ActualSize => Spanish ? "Tamaño real" : "Actual size";
    public string ShapesCopied(int count) => count == 1
        ? Spanish ? "Imagen y forma copiadas  ·  Ctrl+V duplica la forma" : "Image and shape copied  ·  Ctrl+V duplicates the shape"
        : Spanish ? $"Imagen y {count} formas copiadas  ·  Ctrl+V las duplica" : $"Image and {count} shapes copied  ·  Ctrl+V duplicates them";
    public string CopiedToClipboard => Spanish ? "Copiado al portapapeles" : "Copied to clipboard";
    public string Captured => Spanish ? "Captura realizada" : "Captured";
    public string Save => Spanish ? "Guardar" : "Save";
    public string PinToScreen => Spanish ? "Fijar en pantalla" : "Pin to screen";
    public string ResizeImage => Spanish ? "Redimensionar imagen" : "Resize image";
    public string ResizeTitle => Spanish ? "Ajustar la imagen al editor" : "Resize image to fit the editor";
    public string ResizeExplanation => Spanish ? "Para que el editor funcione con fluidez, SnapMark ajustará el lado más largo a 2000 px y mantendrá las proporciones." : "To keep the editor responsive, SnapMark will scale the longest side to 2000 px and preserve the aspect ratio.";
    public string OriginalSize => Spanish ? "Tamaño original" : "Original size";
    public string ResizedSize => Spanish ? "Nuevo tamaño" : "Resized size";
    public string ResizeAndOpen => Spanish ? "Ajustar y abrir" : "Resize and open";
    public string UndoCtrlZ => Spanish ? "Deshacer (Ctrl+Z)" : "Undo (Ctrl+Z)";
    public string RedoCtrlY => Spanish ? "Rehacer (Ctrl+Y)" : "Redo (Ctrl+Y)";
    public string CopyTextFromImageOCR => Spanish ? "Copiar texto de la imagen · OCR (Ctrl+Mayús+C)" : "Copy text from image · OCR (Ctrl+Shift+C)";
    public string PinToScreenCtrlP => Spanish ? "Fijar en pantalla (Ctrl+P)" : "Pin to screen (Ctrl+P)";
    public string BackgroundRemoveBlurOrReplace => Spanish ? "Fondo · quitar, desenfocar o sustituir con IA local" : "Background · remove, blur or replace it (AI, runs on this PC)";
    public string BeautifyBackgroundPaddingRoundedCorners => Spanish ? "Dar estilo · fondo, margen, esquinas redondeadas y sombra" : "Beautify · background, padding, rounded corners, shadow";
    public string TextDesignTooltip => Spanish ? "Diseñar texto · convierte texto o código en una imagen (Ctrl+T)" : "Beautify text · paste text or code and turn it into an image (Ctrl+T)";
    public string OpenTooltip => Spanish ? "Abrir imagen (Ctrl+O) · también puedes arrastrarla o pegarla (Ctrl+V)" : "Open image… (Ctrl+O) · or drop / paste one (Ctrl+V)";
    public string NewCaptureCtrlN => Spanish ? "Nueva captura (Ctrl+N)" : "New capture (Ctrl+N)";
    public string SaveAsCtrlS => Spanish ? "Guardar como… (Ctrl+S)" : "Save as… (Ctrl+S)";
    public string CopyToClipboardCtrlC => Spanish ? "Copiar al portapapeles (Ctrl+C)" : "Copy to clipboard (Ctrl+C)";
    public string SelectMoveResizeRotateV => Spanish ? "Seleccionar · mover, redimensionar y girar (V)" : "Select · move, resize, rotate (V)";
    public string ArrowA => Spanish ? "Flecha (A)" : "Arrow (A)";
    public string CurvedArrowTooltip => Spanish ? "Flecha curva (C) · arrastra el punto central para curvarla" : "Curved arrow (C) · drag the middle dot to bend";
    public string LineTooltip => Spanish ? "Línea (L) · Mayús para ajustar a 45°" : "Line (L) · Shift snaps to 45°";
    public string RectangleRShiftForSquare => Spanish ? "Rectángulo (R) · Mayús para dibujar un cuadrado" : "Rectangle (R) · Shift for square";
    public string EllipseTooltip => Spanish ? "Elipse (E) · Mayús para dibujar un círculo" : "Circle / ellipse (E) · Shift for circle";
    public string FreehandPenP => Spanish ? "Lápiz a mano alzada (P)" : "Freehand pen (P)";
    public string HighlighterTooltip => Spanish ? "Resaltador (H) · Mayús para un trazo recto" : "Highlighter (H) · Shift for a straight stroke";
    public string TextTClickToType => Spanish ? "Texto (T) · clic para escribir e Intro para terminar" : "Text (T) · click to type, Enter to finish";
    public string StepsTooltip => Spanish ? "Numeración (N) · clic para colocar 1, 2, 3…" : "Step numbers (N) · click to place 1, 2, 3…";
    public string BlurAreaB => Spanish ? "Desenfocar zona (B)" : "Blur area (B)";
    public string PixelateAreaX => Spanish ? "Pixelar zona (X)" : "Pixelate area (X)";
    public string SpotlightTooltip => Spanish ? "Destacar (F) · oscurece todo salvo la zona elegida" : "Spotlight (F) · darkens everything except the area";
    public string CropKEnterToApply => Spanish ? "Recortar (K) · Intro para aplicar y Esc para cancelar" : "Crop (K) · Enter to apply, Esc to cancel";
    public string LineWidthTooltip => Spanish ? "Grosor en píxeles · ajusta con la rueda del ratón" : "Line width in px (mouse wheel to fine-tune)";
    public string BorderTooltip => Spanish ? "Borde de la figura o el texto" : "Border around the shape or text";
    public string Border => Spanish ? "Borde" : "Border";
    public string IntensityBlurRadiusPixelSize => Spanish ? "Intensidad del desenfoque o tamaño del píxel · ajusta con la rueda" : "Intensity: blur radius / pixel size (mouse wheel to fine-tune)";
    public string Intensity => Spanish ? "Intensidad" : "Intensity";
    public string TextStepSizeInPx => Spanish ? "Tamaño del texto o número en píxeles · ajusta con la rueda" : "Text / step size in px (mouse wheel to fine-tune)";
    public string PaintWhatShouldBeBackground => Spanish ? "Pinta el fondo que se desenfocará o quitará · X para cambiar" : "Paint what should be background (blurred / removed) · X switches";
    public string Background => Spanish ? "Fondo" : "Background";
    public string SubjectTooltip => Spanish ? "Pinta el sujeto que se mantendrá nítido · X para cambiar" : "Paint what should stay as subject (sharp) · X switches";
    public string Subject => Spanish ? "Sujeto" : "Subject";
    public string Protect => Spanish ? "Proteger" : "Protect";
    public string KeepSharpInBlurOnly => Spanish ? "Mantener nítido solo al desenfocar" : "Keep sharp in Blur only";
    public string SelectObject => Spanish ? "Elegir objeto" : "Select object";
    public string Next => Spanish ? "Siguiente" : "Next";
    public string Apply => Spanish ? "Aplicar" : "Apply";
    public string BrushSizeAndToChange => Spanish ? "Tamaño del pincel · usa [ y ] para ajustarlo" : "Brush size · [ and ] to change";
    public string Done => Spanish ? "Listo" : "Done";
    public string FinishRefiningEnterEsc => Spanish ? "Terminar el ajuste (Intro / Esc)" : "Finish refining (Enter / Esc)";
    public string ApplyCrop => Spanish ? "Recortar" : "Apply crop";
    public string LocalProcessing => Spanish ? "Procesamiento local · la imagen se queda en tu equipo" : "Running on this PC · nothing leaves your computer";
    public string ZoomTooltip => Spanish ? "Ctrl + rueda para ampliar · Ctrl+0 ajustar · Ctrl+1 tamaño real" : "Ctrl + wheel to zoom · Ctrl+0 fit · Ctrl+1 actual size";
    public string EditorHint => Spanish ? "Ctrl+clic selección múltiple  ·  Supr eliminar  ·  Alt desde el centro  ·  Ctrl+Z deshacer  ·  Ctrl+C copiar  ·  Ctrl+S guardar" : "Ctrl+click multi-select  ·  Del delete  ·  Shift constrain  ·  Alt from center  ·  Ctrl+Z undo  ·  Ctrl+C copy  ·  Ctrl+S save";
    public string RefineHint => Spanish ? "Arrastra para pintar  ·  X fondo / sujeto  ·  [ ] tamaño  ·  Ctrl+Z deshacer  ·  Intro / Esc terminar" : "Drag to paint  ·  X background / subject  ·  [ ] brush size  ·  Ctrl+Z undo stroke  ·  Enter / Esc done";
    public string HomeHint => Spanish ? "Ctrl+N capturar  ·  Ctrl+O abrir  ·  Ctrl+V pegar  ·  Ctrl+T diseñar texto" : "Ctrl+N new capture  ·  Ctrl+O open  ·  Ctrl+V paste  ·  Ctrl+T beautify text  ·  or drop an image";
    public string Dim => Spanish ? "Atenuar" : "Dim";
    public string CloseEsc => Spanish ? "Cerrar (Esc)" : "Close (Esc)";
    public string DragToMove => Spanish ? "Arrastra para mover" : "Drag to move";
    public string On => Spanish ? "Sí" : "On";
    public string Off => Spanish ? "No" : "Off";
    public string Size => Spanish ? "Tamaño" : "Size";
    public string Colour => Spanish ? "Color" : "Color";
    public string ReadingText => Spanish ? "Leyendo texto…" : "Reading text…";
    public string NoOcrLanguage => Spanish ? "No hay ningún idioma de OCR instalado en Windows" : "No OCR language installed in Windows";
    public string NoTextFound => Spanish ? "No se encontró texto" : "No text found";
    public string ClipboardIsBusyTryAgain => Spanish ? "El portapapeles está ocupado. Inténtalo de nuevo." : "Clipboard is busy, try again";
    public string OCRFailed => Spanish ? "No se pudo leer el texto: " : "OCR failed: ";
    public string Beautify => Spanish ? "Dar estilo" : "Beautify";
    public string BestMatch => Spanish ? "Mejor opción" : "Best match";
    public string BestMatchTooltip => Spanish ? "Fondos con mejor contraste (✦) · haz clic para ver el siguiente" : "Backgrounds that stand out best against this image (marked with ✦) · click to go to the next one";
    public string Padding => Spanish ? "Margen" : "Padding";
    public string Corners => Spanish ? "Esquinas" : "Corners";
    public string Shadow => Spanish ? "Sombra" : "Shadow";
    public string LocalSubjectDetection => Spanish ? "Detección del sujeto en tu equipo" : "Smart subject detection · private, on your PC";
    public string NewImprovementsForYourPhotos => Spanish ? "Mejora el fondo de tus fotos" : "Improve your photo backgrounds";
    public string RemoveBlurOrReplaceBackgrounds => Spanish ? "Quita, desenfoca o cambia el fondo con un clic." : "Remove, blur or replace backgrounds with one click.";
    public string OfflinePrivacy => Spanish ? "Sin conexión · tus fotos se quedan en tu equipo" : "Works offline · your photos stay on this PC";
    public string SetupHint => Spanish ? "Preparando las mejoras… Verás el progreso en la imagen." : "Setting up… you can follow it on the image.";
    public string UseCurrentTools => Spanish ? "Seguir sin descargar" : "Use current tools";
    public string NotNow => Spanish ? "Ahora no" : "Not now";
    public string Retry => Spanish ? "Reintentar" : "Retry";
    public string GetImprovements => Spanish ? "Descargar mejoras" : "Get improvements";
    public string EnableTools => Spanish ? "Activar herramientas" : "Enable tools";
    public string Remove => Spanish ? "Quitar" : "Remove";
    public string Blur => Spanish ? "Desenfocar" : "Blur";
    public string Replace => Spanish ? "Cambiar" : "Replace";
    public string SmartDepth => Spanish ? "Por distancia" : "Smart depth";
    public string Uniform => Spanish ? "Uniforme" : "Uniform";
    public string DepthEffect => Spanish ? "Profundidad" : "Depth effect";
    public string PickAFocusPoint => Spanish ? "Elegir punto de enfoque" : "Pick a focus point";
    public string ResetFocusToSubject => Spanish ? "Volver a enfocar al sujeto" : "Reset focus to subject";
    public string FocusTooltip => Spanish ? "El sujeto seguirá nítido. Haz clic en la foto para enfocar también otra distancia." : "The subject always stays sharp. Click the photo to keep another distance sharp too.";
    public string TransparentBackgroundSaveAsPNG => Spanish ? "Fondo transparente. Guarda en PNG para conservarlo o pega en una aplicación compatible con PNG." : "Transparent background. Save as PNG to keep it; pasting keeps it in apps that support PNG.";
    public string EdgeSoftness => Spanish ? "Suavizado" : "Edge softness";
    public string EdgeOffset => Spanish ? "Desplazar borde" : "Edge offset";
    public string RefineBrushOrSelectObject => Spanish ? "Afinar con pincel o elegir objeto" : "Refine with a brush or select an object";
    public string RefineWithABrush => Spanish ? "Afinar con pincel" : "Refine with a brush";
    public string EdgeHint => Spanish ? "Usa valores negativos para contraer el borde y positivos para ampliarlo. Pon ambos controles a cero para un recorte preciso." : "Use a negative offset to trim the edge or a positive one to expand it. Set both controls to zero for a precise cut.";
    public string ApplyRemoveBlurOrReplace => Spanish ? "Primero quita, desenfoca o cambia el fondo" : "Apply Remove, Blur or Replace first";
    public string FocusPrompt => Spanish ? "Haz clic para mantener nítida esa distancia" : "Click a point to keep that distance sharp";
    public string RefinePrompt => Spanish ? "Pinta para afinar o pulsa «Elegir objeto»" : "Paint to refine or click Select object";
    public string PaintToRefineXSwitches => Spanish ? "Pinta para afinar · X alterna entre fondo y sujeto" : "Paint to refine · X switches background and subject";
    public string ClickToSetFocusEsc => Spanish ? "Haz clic para enfocar · Esc para cancelar" : "Click to set focus · Esc to cancel";
    public string ObjectPreviewHint => Spanish ? "Clic para previsualizar · Siguiente para ver opciones · Intro para aplicar · Esc para cancelar" : "Click to preview · Next for alternatives · Enter to apply · Esc to cancel";
    public string UseBrush => Spanish ? "Usar pincel" : "Use brush";
    public string SelectObjectHint => Spanish ? "Haz clic en un objeto · Siguiente cambia la selección · Intro la aplica" : "Click an object · Next changes the selection · Enter applies it";
    public string SelectionError => Spanish ? "No se pudo seleccionar el objeto. Prueba otro punto o usa el pincel." : "Couldn't select this object. Try another point or use the brush.";
    public string TheBackgroundEffectWasUndone => Spanish ? "Se deshizo el efecto de fondo. Vuelve a aplicarlo para afinar." : "The background effect was undone · apply it again to refine";
    public string RefineError => Spanish ? "No se pudo ajustar esta zona. Inténtalo otra vez." : "Couldn't refine this area. Try again.";
    public string SetupCancelled => Spanish ? "Descarga cancelada." : "Setup cancelled.";
    public string SetupError => Spanish ? "No se pudo terminar la descarga. Comprueba tu conexión e inténtalo de nuevo." : "Couldn't finish the setup. Check your internet connection and try again.";
    public string BackgroundMagicIsReady => Spanish ? "Las herramientas de fondo están listas" : "Background magic is ready";
    public string PreparingBackgroundTools => Spanish ? "Preparando las herramientas de fondo…" : "Preparing background tools…";
    public string OneTimeSetupWorksOffline => Spanish ? "Una sola descarga · después funciona sin conexión" : "One-time setup · works offline afterwards";
    public string Connecting => Spanish ? "Conectando…" : "Connecting…";
    public string CheckingEverythingIsReady => Spanish ? "Comprobando la descarga…" : "Checking everything is ready…";
    public string AddingThisImprovementToSnapMark => Spanish ? "Añadiendo esta mejora a SnapMark…" : "Adding this improvement to SnapMark…";
    public string FinishingThisStep => Spanish ? "Terminando este paso…" : "Finishing this step…";
    public string AlmostDone => Spanish ? "ya casi está" : "almost done";
    public string DetectingTheSubject => Spanish ? "Detectando el sujeto…" : "Detecting the subject…";
    public string AnalysisError => Spanish ? "No se pudo analizar la imagen. Inténtalo de nuevo." : "Something went wrong while looking at the image. Please try again.";
    public string FindingSubject => Spanish ? "Buscando al protagonista de la foto…" : "Finding the star of your photo…";
    public string MovingBackground => Spanish ? "Dejando el fondo en segundo plano…" : "Isolating the background…";
    public string TracingEveryStrandOfHair => Spanish ? "Perfilando cada cabello…" : "Tracing every strand of hair…";
    public string AnalyzingDetails => Spanish ? "Reconociendo los detalles…" : "Identifying details…";
    public string SeparatingSubject => Spanish ? "Separando el sujeto del fondo…" : "Separating the subject from the crowd…";
    public string PolishingTheEdges => Spanish ? "Afinando los bordes…" : "Polishing the edges…";
    public string Finishing => Spanish ? "Ya casi está…" : "Finishing touches…";
    public string FindingTheObject => Spanish ? "Buscando el objeto…" : "Finding the object…";
    public string AdjustingDepthOfField => Spanish ? "Ajustando la profundidad de campo…" : "Adjusting depth of field…";
    public string BlurringTheBackground => Spanish ? "Desenfocando el fondo…" : "Blurring the background…";
    public string CuttingOutTheSubject => Spanish ? "Recortando el sujeto…" : "Cutting out the subject…";
    public string SettingUpANewBackdrop => Spanish ? "Preparando el nuevo fondo…" : "Setting up a new backdrop…";
    public string SmartObjectSelection => Spanish ? "Selección inteligente de objetos" : "Smart object selection";
    public string NaturalDepthOfField => Spanish ? "Profundidad de campo natural" : "Natural depth of field";
    public string PreciseBackgroundRemoval => Spanish ? "Eliminación precisa del fondo" : "Precise background removal";
    public string PreparationError => Spanish ? "No se pudo preparar esta mejora. Inténtalo de nuevo." : "Couldn't prepare this improvement. Please retry.";
    public string FileNameTooltip => Spanish ? "Escribe un nombre de archivo, como app.js, para detectar el lenguaje." : "Enter a file name such as app.js to detect the language.";
    public string Untitled => Spanish ? "sin título" : "untitled";
    public string Paste => Spanish ? "Pegar" : "Paste";
    public string ReplaceWithTheClipboardText => Spanish ? "Reemplazar por el texto del portapapeles (Ctrl+V)" : "Replace with the clipboard text (Ctrl+V)";
    public string Clear => Spanish ? "Limpiar" : "Clear";
    public string ClearTheText => Spanish ? "Borrar el texto" : "Clear the text";
    public string AnnotateTooltip => Spanish ? "Abrir en el editor para anotar (Ctrl+E)" : "Open in the editor to annotate (Ctrl+E)";
    public string UploadImgur => Spanish ? "Subir imagen a Imgur" : "Upload image to Imgur";
    public string CopyImage => Spanish ? "Copiar imagen" : "Copy image";
    public string CopyImageTooltip => Spanish ? "Copiar imagen al portapapeles (Ctrl+C)" : "Copy image to clipboard (Ctrl+C)";
    public string Source => Spanish ? "Texto original" : "Source";
    public string SourceHint => Spanish ? "edita aquí para ver los cambios al escribir" : "edit here · the preview updates as you type";
    public string ClipboardEmpty => Spanish ? "No hay texto en el portapapeles" : "There is no text in the clipboard";
    public string PastedLooksLikeText => Spanish ? "Texto pegado" : "Text pasted";
    public string FileTooLarge => Spanish ? "El archivo es demasiado grande" : "File too large";
    public string CouldNotOpen => Spanish ? "No se pudo abrir: " : "Could not open: ";
    public string PasteSomeCodeCtrlV => Spanish ? "// Pega código (Ctrl+V)" : "// Paste some code (Ctrl+V)";
    public string PasteOrTypeSomeText => Spanish ? "Pega o escribe texto (Ctrl+V)" : "Paste or type some text (Ctrl+V)";
    public string DetectedText => Spanish ? "Texto detectado" : "Detected: text";
    public string Text => Spanish ? "Texto" : "Text";
    public string PasteFirst => Spanish ? "Pega un texto para crear la imagen" : "Nothing to render yet: paste some text";
    public string ImageCopiedToClipboard => Spanish ? "Imagen copiada al portapapeles" : "Image copied to clipboard";
    public string TextDesignSubtitle => Spanish ? "Convierte texto o código en una imagen." : "Paste text or code and turn it into an image.";
    public string Content => Spanish ? "Contenido" : "Content";
    public string Code => Spanish ? "Código" : "Code";
    public string Indentation => Spanish ? "Sangría" : "Indentation";
    public string Keep => Spanish ? "Conservar" : "Keep";
    public string Option2Spaces => Spanish ? "2 espacios" : "2 spaces";
    public string Option4Spaces => Spanish ? "4 espacios" : "4 spaces";
    public string LineNumbers => Spanish ? "Números de línea" : "Line numbers";
    public string Alignment => Spanish ? "Alineación" : "Alignment";
    public string Left => Spanish ? "Izquierda" : "Left";
    public string Center => Spanish ? "Centro" : "Center";
    public string Right => Spanish ? "Derecha" : "Right";
    public string Justify => Spanish ? "Justificar" : "Justify";
    public string Width => Spanish ? "Ancho" : "Width";
    public string Typography => Spanish ? "Tipografía" : "Typography";
    public string LineHeight => Spanish ? "Interlineado" : "Line height";
    public string Theme => Spanish ? "Tema" : "Theme";
    public string Dark => Spanish ? "Oscuro" : "Dark";
    public string Light => Spanish ? "Claro" : "Light";
    public string Window => Spanish ? "Ventana" : "Window";
    public string MacOSWindowBar => Spanish ? "Barra de ventana de macOS" : "macOS window bar";
    public string TitleTooltip => Spanish ? "Pulsa el título de la vista previa para nombrar el archivo. La extensión indica el lenguaje." : "Click the title in the preview to name the file (e.g. app.js picks the language)";
    public string Transparent => Spanish ? "Transparente" : "Transparent";
    public string ExportSize => Spanish ? "Tamaño de exportación" : "Export size";
    public string ExportScaleTooltip => Spanish ? "2x mejora la nitidez en pantallas de alta resolución y documentos" : "2x gives crisp text on high-DPI screens and in docs";
    public string AutoDetect => Spanish ? "Detección automática" : "Auto-detect";
    public string Monospace => Spanish ? "Monoespaciada" : "Monospace";
    public string Proportional => Spanish ? "Proporcional" : "Proportional";
    public string TheTextIsTooLong => Spanish ? "El texto es demasiado largo para convertirlo en imagen." : "The text is too long to render as an image.";
    public string ProgrammingLanguage => Spanish ? "Lenguaje" : "Language";
}
