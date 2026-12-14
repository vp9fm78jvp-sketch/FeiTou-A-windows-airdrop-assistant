[简体中文](../README.md) · [English](README.en.md) · [Русский](README.ru.md) · [Español](README.es.md) · [Português](README.pt-PT.md) · [Français](README.fr.md) · [Deutsch](README.de.md) · [日本語](README.ja.md) · [한국어](README.ko.md) · [繁體中文](README.zh-TW.md)

# FeiTou 1.3.1 · AirDrop para Windows

Comparte archivos, fotos, vídeos y texto entre un PC y un iPhone. En el teléfono basta con usar **Compartir → AirDrop**. No hace falta escanear códigos QR, abrir una página web ni instalar otra aplicación en el iPhone.

> [!WARNING]
> Este cliente de terceros es experimental. La validación con un iPhone real sigue pendiente. Requiere **Windows 11 x64** y un adaptador Wi-Fi PCI compatible de Intel, Realtek o MediaTek. Al activar AirDrop, el controlador inalámbrico cambia temporalmente. **Pueden interrumpirse el Wi-Fi, Clash Party, el Escritorio remoto y las descargas.** Lee el [aviso de instalación](../installer/Notice.es.txt) antes de continuar.

<p align="center">
  <img src="idle.es.png" width="45%" alt="FeiTou en espera" />
  <img src="invite.es.png" width="45%" alt="Confirmación de recepción de dos vídeos" />
</p>

<p align="center"><sub>Vista previa sin conexión con un dispositivo y una solicitud simulados</sub></p>

## Cambiar el idioma

Abre el menú del globo terráqueo en la esquina superior derecha y elige uno de los diez idiomas. El cambio es inmediato y se guarda para tu cuenta de Windows. La primera vez, FeiTou usa el idioma de pantalla de Windows o, si no está disponible, el inglés. El idioma del instalador se elige por separado. El nombre del PC que ve el iPhone no cambia.

## Comprobación de compatibilidad integrada y actualización

El instalador comprueba automáticamente el equipo sin instalar controladores ni cambiar la conexión Wi-Fi durante la prueba. Selecciona **Copiar resultados** o **Volver a probar**. Tras la instalación, elige **Comprobar** en la ventana principal de FeiTou. No necesitas otra herramienta.

Para actualizar, finaliza la sesión y haz clic en **Salir de FeiTou** en la esquina inferior derecha de la ventana anterior. Si solo cierras la ventana, FeiTou sigue en la bandeja del sistema. Desinstala la versión anterior en Configuración de Windows y ejecuta el instalador completo de la nueva versión.

## Del iPhone al PC

1. Activa el Wi-Fi y Bluetooth en ambos dispositivos. Desactiva el punto de acceso personal. En FeiTou, haz clic en **Activar AirDrop** y espera hasta que aparezca **Listo para recibir**.
2. En Fotos o Archivos, toca **Compartir → AirDrop** y elige el nombre del PC que aparece en FeiTou.
3. Comprueba el remitente y el número de archivos. Haz clic en **Aceptar y guardar**. Los archivos se guardan en `%USERPROFILE%\Downloads\飞投接收`.

## Del PC al iPhone

1. En el iPhone, permite recibir por AirDrop de **Todos durante 10 minutos** y mantén la pantalla encendida. En el PC, pulsa **Activar AirDrop**. Puedes buscar antes de elegir archivos.
2. En **Enviar al iPhone**, el apartado **Dispositivos de destino** siempre está visible. **Haz clic en el nombre de tu iPhone**, aunque sea el único de la lista. Si no aparece, pulsa **Actualizar**.
3. Arrastra archivos a FeiTou o pega texto o un enlace. Pulsa **Enviar** y acepta la transferencia en el iPhone. El texto sin formato se envía como archivo de texto UTF-8.

Selecciona varios archivos con **Añadir archivos** o arrástralos juntos o por tandas. La lista muestra el total. Pulsa **×** para quitar un elemento o **Vaciar lista** para quitarlos todos. Los originales se conservan.

FeiTou no admite la autenticación con la cuenta de Apple, el modo «Solo contactos» ni los códigos de AirDrop. Consulta la [guía de Apple](https://support.apple.com/119857) para configurar el teléfono.

## Si el iPhone se queda esperando

Cancela la solicitud pendiente en el iPhone y pulsa **Actualizar** en FeiTou. Esta acción reinicia solo el motor de transferencia de la aplicación y mantiene el adaptador Wi-Fi en su modo actual. Espera a que aparezca **Listo para recibir** y vuelve a seleccionar el PC en el iPhone.

| Estado en FeiTou | Qué hacer |
| --- | --- |
| Listo para recibir | El PC aún no ha recibido ninguna conexión. Acerca los dispositivos y comprueba el Bluetooth en ambos. |
| Esperando archivos | El teléfono se ha conectado, pero aún no ha enviado la solicitud. Dale tiempo para preparar los vídeos. |
| Solicitud entrante | Confirma la recepción en el PC. Rechaza los archivos o remitentes que no reconozcas. |
| Esperando la transferencia | Ya has aceptado, pero los datos aún no han llegado. Mantén la pantalla encendida, comprueba que puedas abrir el original en el teléfono y prueba con una foto. |

Si el problema persiste, selecciona **Modo compatible** para fijar el canal 6. Pulsa **Reintentar en modo auto** para volver a la selección automática del canal. **Cambiar de modo interrumpe la conexión inalámbrica.**

Una transferencia interrumpida no se puede reanudar en otra sesión. Comprueba lo que ya se ha guardado antes de volver a enviar los archivos en grupos pequeños. Conserva los originales hasta verificar las copias.

## Instalación y recuperación de Wi-Fi

- Necesitas permisos de administrador. El instalador detecta automáticamente los adaptadores Wi-Fi mediante 35 identificadores PCI. La compatibilidad también depende del controlador, del firmware y, en algunos modelos, del identificador del subsistema. La instalación se detiene si no hay coincidencias o si hay varios candidatos. Los adaptadores Wi-Fi USB no son compatibles.
- El instalador crea un certificado de firma de código, añade el certificado público a los almacenes locales de entidades de certificación raíz de confianza y de editores de confianza, y elimina la clave privada tras la firma. También añade el controlador proxy WinAWDL, un servicio del sistema de inicio automático y dos reglas de entrada del firewall limitadas al receptor y a direcciones IPv6 de vínculo local.
- En espera, Windows controla el adaptador y el iPhone no puede detectar el PC. Cerrar la ventana deja FeiTou en el área de notificación. FeiTou intenta devolver el control a Windows unos 5 segundos después de la transferencia o tras unos 4 minutos de inactividad. Para hacerlo antes, pulsa **Parar y recuperar Wi-Fi**.
- Si el Wi-Fi no vuelve, sal de FeiTou y ejecuta **FeiTou · Recuperación de emergencia de Wi-Fi** desde Inicio. Esta acción desactiva el servicio. Para desinstalar FeiTou, abre «Aplicaciones instaladas» en Configuración de Windows.

## Desarrollo y pruebas

[Compilación y pruebas](../BUILD.md) · [Componentes y fuentes](../THIRD_PARTY.md) · [Licencia](../LICENSE)

El cliente usa C# y WPF, el servicio inalámbrico usa Rust y el componente Intel usa C++. En una prueba local de bucle invertido IPv6 se verificaron los valores SHA-256 de 17 vídeos simulados, el envío de texto en chino en sentido inverso y el rechazo de una solicitud. No se probaron la conexión inalámbrica real, el cambio de controlador, la conversión de vídeos ni la recuperación de la red.

FeiTou utiliza [nekodrop](https://github.com/zheznanohana/nekodrop) y otros componentes de código abierto. El cliente de escritorio y las modificaciones locales se distribuyen con GPL-2.0-only. Los componentes de terceros conservan sus propias licencias. FeiTou es independiente de Apple y no cuenta con su certificación.
