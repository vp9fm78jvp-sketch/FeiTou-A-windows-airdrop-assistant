[简体中文](../README.md) · [English](README.en.md) · [Русский](README.ru.md) · [Español](README.es.md) · [Português](README.pt-PT.md) · [Français](README.fr.md) · [Deutsch](README.de.md) · [日本語](README.ja.md) · [한국어](README.ko.md) · [繁體中文](README.zh-TW.md)

# FeiTou 1.2 · AirDrop para Windows

Partilhe ficheiros, fotografias, vídeos e texto entre o computador e o iPhone. No telefone, use **Partilhar → AirDrop**. Não precisa de ler códigos QR, abrir uma página web ou instalar outra aplicação no iPhone.

> [!WARNING]
> Este cliente de terceiros é experimental. A validação com um iPhone real ainda está por concluir. Destina-se ao **Windows 11 x64 num Lenovo 83D2 com uma variante específica do Intel AX203**. A ativação do AirDrop muda temporariamente o controlador. **O Wi-Fi, o Clash Party, o Ambiente de Trabalho Remoto e as transferências de ficheiros podem sofrer interrupções.** Leia o [aviso de instalação](../installer/Notice.pt-PT.txt) antes de continuar.

<p align="center">
  <img src="idle.pt-PT.png" width="45%" alt="FeiTou em espera" />
  <img src="invite.pt-PT.png" width="45%" alt="Confirmação da receção de dois vídeos" />
</p>

<p align="center"><sub>Demonstração offline com um dispositivo e um pedido simulados</sub></p>

## Mudar de idioma

Abra o menu com o ícone do globo no canto superior direito e escolha um dos dez idiomas. A alteração é imediata e fica guardada na sua conta do Windows. No primeiro arranque, o FeiTou usa o idioma de apresentação do Windows ou o inglês, se o idioma não estiver disponível. O instalador tem um seletor independente. O nome do computador apresentado no iPhone mantém-se.

## Do iPhone para o computador

1. Ative o Wi-Fi e o Bluetooth nos dois dispositivos. Desative o Hotspot pessoal. No FeiTou, clique em **Ativar AirDrop** e aguarde até aparecer **Pronto a receber**.
2. Em Fotografias ou Ficheiros, toque em **Partilhar → AirDrop** e escolha o nome do computador que aparece no FeiTou.
3. Confirme o remetente e o número de ficheiros. Clique em **Aceitar e guardar**. Os ficheiros ficam em `%USERPROFILE%\Downloads\飞投接收`.

## Do computador para o iPhone

No iPhone, permita a receção por AirDrop de **Todas as pessoas durante 10 minutos** e mantenha o ecrã ligado. O FeiTou só procura dispositivos próximos quando clica em **Ativar AirDrop**. Não é preciso escolher os ficheiros antes da pesquisa. Arraste ficheiros para o FeiTou ou cole texto ou uma ligação. Escolha o iPhone e clique em **Enviar**. Aceite a transferência no iPhone. O texto simples é enviado num ficheiro UTF-8.

O FeiTou não suporta autenticação com a conta Apple, o modo «Só contactos» nem códigos do AirDrop. Consulte o [guia da Apple](https://support.apple.com/119857) para configurar o iPhone.

## Se o iPhone ficar à espera

Cancele o pedido pendente no iPhone e clique em **Atualizar** no FeiTou. Esta ação reinicia apenas o motor de transferência da aplicação e mantém o adaptador Wi-Fi no modo atual. Aguarde até aparecer **Pronto a receber** e volte a escolher o computador no iPhone.

| Estado no FeiTou | O que fazer |
| --- | --- |
| Pronto a receber | O computador ainda não recebeu nenhuma ligação. Aproxime os dispositivos e verifique o Bluetooth em ambos. |
| A aguardar ficheiros | O telefone já se ligou, mas ainda não enviou o pedido. Aguarde enquanto prepara os vídeos. |
| Pedido recebido | Confirme a receção no computador. Recuse pedidos de remetentes desconhecidos ou com ficheiros inesperados. |
| A aguardar a transferência | Já aceitou o pedido, mas ainda não chegaram dados. Mantenha o ecrã ligado, verifique se consegue abrir o original no telefone e experimente uma fotografia. |

Se o problema persistir, selecione **Modo compatível** para fixar o canal 6. Clique em **Repetir em modo auto** para repor a seleção automática do canal. **A mudança de modo interrompe a ligação sem fios.**

Não é possível retomar uma transferência interrompida noutra sessão. Verifique os ficheiros guardados antes de voltar a enviar em pequenos grupos. Conserve os originais até confirmar as cópias.

## Instalação e recuperação do Wi-Fi

- A instalação exige permissões de administrador. Mantenha as verificações do modelo, do identificador de hardware do adaptador e do controlador Intel.
- O instalador cria um certificado de assinatura de código, adiciona o certificado público aos arquivos locais de autoridades de certificação de raiz fidedignas e fabricantes fidedignos e elimina a chave privada após a assinatura. Instala também o controlador proxy WinAWDL, um serviço de sistema de arranque automático e duas regras de entrada da firewall restritas ao processo de receção e a endereços IPv6 de ligação local.
- Em espera, o Windows controla o adaptador e o iPhone não deteta o computador. Ao fechar a janela, o FeiTou fica na área de notificação. A aplicação tenta devolver o controlo ao Windows cerca de 5 segundos após a transferência ou ao fim de 4 minutos de inatividade. Para o fazer mais cedo, clique em **Parar e repor o Wi-Fi**.
- Se o Wi-Fi não voltar, saia do FeiTou e execute **FeiTou · Recuperação de emergência do Wi-Fi** no menu Iniciar. Esta ação desativa o serviço. Para desinstalar, abra «Aplicações instaladas» nas Definições do Windows.

## Desenvolvimento e testes

[Compilação e testes](../BUILD.md) · [Componentes e fontes](../THIRD_PARTY.md) · [Licença](../LICENSE)

O cliente usa C# e WPF, o serviço usa Rust e o componente Intel usa C++. Os testes locais em loopback IPv6 verificaram os valores SHA-256 de 17 vídeos simulados, o envio de texto em chinês no sentido inverso e a recusa de um pedido. Não avaliaram a ligação sem fios real, a mudança de controlador, a conversão de vídeos nem a recuperação da rede.

O FeiTou utiliza [nekodrop](https://github.com/zheznanohana/nekodrop) e outros componentes de código aberto. O cliente e as alterações locais estão disponíveis ao abrigo da GPL-2.0-only. Os restantes componentes mantêm as suas licenças. O FeiTou é independente da Apple e não tem certificação da empresa.
