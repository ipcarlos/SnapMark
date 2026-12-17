<p align="center"><img src="docs/snapmark.png" width="88" alt=""></p>
<h1 align="center">SnapMark</h1>

Captura una ventana, explica un problema con flechas y pasos numerados o convierte un fragmento de código en una imagen.

**[Descargar para Windows x64](https://github.com/ipcarlos/SnapMark/releases/latest)** · [Manual completo en inglés](README.md)

La versión 1.3.4 incluye .NET 10. No necesitas instalarlo por separado. El instalador aún no tiene firma digital de Windows.

## Tu primera captura

1. Pulsa **Ctrl + Impr Pant**, selecciona una región y pulsa **Intro**.
2. Pulsa **A** para añadir una flecha o **T** para escribir. Puedes cambiar el idioma en Ajustes.
3. Copia con **Ctrl + C** o guarda con **Ctrl + S**. Para extraer texto usa **Ctrl + Mayús + C**.

## Compartir con Imgur en la versión 1.3.4

En el editor de imágenes o en Beautify text, pulsa la flecha hacia arriba junto a Guardar. Revisa la vista previa, confirma la subida y pulsa **Copiar enlace**. El indicador gira mientras se sube la imagen. Al copiar el enlace, una marca verde confirma que está en el portapapeles. Se envía el PNG final de hasta 20 MB. Cualquiera que tenga la URL podrá verlo y quizá no puedas borrarlo después.

Esta función experimental utiliza la página de Imgur mediante WebView2 en modo privado. No requiere extensión ni iniciar sesión. Si falla al recuperar el enlace, la imagen podría haberse subido. Evita repetir el envío.

## Privacidad

La edición y el OCR se realizan en tu equipo. El historial conserva hasta 30 capturas locales por defecto. Puedes desactivarlo en Ajustes y borrar las anteriores desde Historial. Las comprobaciones de actualizaciones contactan con GitHub y los modelos opcionales se descargan de GitHub y Hugging Face.

[Licencia de uso personal y pruebas](LICENSE) · [Atajos y detalles técnicos](README.md#keyboard-shortcuts)
