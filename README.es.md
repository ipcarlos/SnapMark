![SnapMark](docs/snapmark.png)

# SnapMark

Captura una ventana, explica un problema con flechas y pasos numerados o convierte un fragmento de código en una imagen.

**[Descargar para Windows x64](https://github.com/ipcarlos/SnapMark/releases/latest)** · [Tutoriales](#crea-tutoriales-paso-a-paso) · [Manual completo en inglés](README.md)

![Editor de SnapMark con una flecha curva sobre el día del lanzamiento y un recuadro que destaca el aumento de visitas](docs/screenshots/editor-es.png)

SnapMark incluye .NET 10. No necesitas instalarlo por separado. El instalador aún no tiene firma digital de Windows.

## Tu primera captura

1. Pulsa **Ctrl + Impr Pant**, selecciona una región y pulsa **Intro**.
2. Pulsa **A** para añadir una flecha o **T** para escribir. Puedes cambiar el idioma en Ajustes.
3. Copia con **Ctrl + C** o guarda con **Ctrl + S**. Para extraer texto usa **Ctrl + Mayús + C**.

## Crea tutoriales paso a paso

Pulsa **N** para activar **Numeración** y haz clic en cada zona en orden. SnapMark añade los números automáticamente. Pulsa **C** para dibujar una flecha curva y arrastra el punto central para dirigirla sin tapar el contenido.

### Traductor de Google · Traducir y copiar una frase

Pulsa **T** para añadir una instrucción breve junto a cada número. Un círculo ayuda a identificar el botón de copia entre varios iconos parecidos.

![Traductor de Google. 1. Escribe la frase. 2. Elige el idioma de destino. 3. Pulsa el icono de copiar, marcado con un círculo.](docs/screenshots/tutorial-translate-es.png)

### Google Maps · Compartir un lugar

Cuando hay muchos elementos en pantalla, pulsa **F** para activar **Destacar**. En este ejemplo, la búsqueda y la ficha de la Torre Eiffel quedan iluminadas y una flecha señala **Compartir**.

![Google Maps. 1. Busca la Torre Eiffel. 2. Abre su ficha. 3. Pulsa Compartir.](docs/screenshots/tutorial-maps-es.png)

## Dar estilo y compartir

Elige un degradado, ajusta el margen y redondea las esquinas. Si quieres compartir la captura con un enlace, revisa la vista previa antes de subirla.

| Dar estilo | Vista previa de Imgur |
| :---: | :---: |
| ![Degradados, margen, esquinas y sombra](docs/screenshots/beautify-es.png) | ![Vista previa del gráfico antes de subirlo](docs/screenshots/imgur-es.png) |

### Compartir con Imgur

En el editor de imágenes o en **Diseñar texto**, pulsa la flecha hacia arriba junto a Guardar. Revisa la vista previa, confirma la subida y pulsa **Copiar enlace**. El indicador gira mientras se sube la imagen. Al copiar el enlace, una marca verde confirma que está en el portapapeles. Se envía el PNG final de hasta 20 MB. Cualquiera que tenga la URL podrá verlo y quizá no puedas borrarlo después.

Esta función experimental utiliza la página de Imgur mediante WebView2 en modo privado. No requiere extensión ni iniciar sesión. Si falla al recuperar el enlace, la imagen podría haberse subido. Evita repetir el envío.

## Desenfocar el fondo de una foto

Abre **Fondo → Desenfocar**. Fíjate en el suelo a la altura de los zapatos y en la hierba junto a las patas del perro. **Uniforme** desenfoca todo el fondo por igual. **Por distancia** conserva más detalle cerca del plano de enfoque y suaviza más las zonas alejadas de ese plano.

| Original | Uniforme | Por distancia |
| :---: | :---: | :---: |
| ![Dos personas al aire libre](docs/screenshots/event-original.jpg) | ![Desenfoque uniforme del entorno](docs/screenshots/event-uniform.jpg) | ![Suelo nítido junto a los pies y palmeras desenfocadas](docs/screenshots/event-smart.jpg) |
| ![Bóxer sobre el césped](docs/screenshots/blur-original.jpg) | ![Césped desenfocado de manera uniforme](docs/screenshots/blur-uniform.jpg) | ![Hierba con más detalle en primer plano y fondo suave](docs/screenshots/blur-smart.jpg) |

Segunda foto · [Boxer dog posing on the grass](https://commons.wikimedia.org/wiki/File:Boxer_dog_posing_on_the_grass.jpg) · Joselodos · [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/). Ambos efectos se aplicaron en SnapMark.

| Panel Fondo | Cómo reproducir el ejemplo |
| --- | --- |
| ![Ajustes de desenfoque por distancia](docs/screenshots/background-es.png) | **Desenfocar** controla la intensidad. Los valores iniciales son **12** y **100 %** de **Profundidad**. Con el modelo de profundidad instalado, se selecciona **Por distancia** de forma predeterminada. Si bajas ese valor a cero, el efecto se vuelve uniforme. Pulsa **Elegir punto de enfoque** y haz clic en la foto para enfocar a otra distancia. |

- **Original** permite comparar el resultado con la foto inicial. **Quitar** deja el fondo transparente. Guarda en PNG para conservarlo. **Cambiar** permite elegir un color o degradado.
- **Suavizado** difumina la transición del contorno. **Desplazar borde** contrae la selección con valores negativos y la amplía con positivos. En el ejemplo ambos están en **0 px**.
- **Afinar con pincel o elegir objeto** permite corregir la selección. Usa **Proteger** para mantener una zona nítida sin añadirla al sujeto.

La primera vez, SnapMark pide permiso para descargar los modelos (unos **265 MB** en una instalación nueva). Después, el procesamiento funciona en tu equipo sin conexión.

## Diseñar texto

Pulsa **Ctrl + T** y pega un fragmento de código. SnapMark detecta el lenguaje y muestra una vista previa con resaltado de sintaxis. Ajusta la tipografía y el fondo antes de copiar la imagen.

![Diseñar texto con código JavaScript que identifica el día con más visitas y una vista previa del resultado](docs/screenshots/code-es.png)

## Actualizar SnapMark

SnapMark busca actualizaciones al iniciarse y cada 6 horas de forma predeterminada. Con esa opción activada, también lo comprueba al abrir **Ajustes**. Para buscarlas en cualquier momento, usa **Ajustes → Actualizaciones → Buscar actualizaciones**. Pulsa **Descargar e instalar**, o **Actualizar** en la barra superior de la pantalla de inicio, y SnapMark descargará la actualización, se cerrará, la instalará y volverá a abrirse. Si tienes trabajo abierto, esperará a que lo cierres y pulses **Instalar y reiniciar**. Puedes consultar el [historial de versiones en GitHub](https://github.com/ipcarlos/SnapMark/releases).

## Privacidad

La edición y el OCR se realizan en tu equipo. El historial conserva hasta 30 capturas locales por defecto. Puedes desactivarlo en Ajustes y borrar las anteriores desde Historial. Las comprobaciones de actualizaciones contactan con GitHub y los modelos opcionales se descargan de GitHub y Hugging Face. Las herramientas de fondo usan ONNX Runtime, de Microsoft, y SnapMark desactiva su telemetría. Antes de hacerlo, puede quedar un evento de inicio en los diagnósticos de Windows.

[Licencia de uso personal y pruebas](LICENSE) · [Atajos y detalles técnicos](README.md#keyboard-shortcuts)
