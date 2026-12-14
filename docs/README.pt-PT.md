[简体中文](../README.md) · [English](README.en.md) · [Русский](README.ru.md) · [Español](README.es.md) · [Português](README.pt-PT.md) · [Français](README.fr.md) · [Deutsch](README.de.md) · [日本語](README.ja.md) · [한국어](README.ko.md) · [繁體中文](README.zh-TW.md)

# FeiTou 1.3.1 · AirDrop para Windows

Partilhe ficheiros, fotografias, vídeos e texto entre o computador e o iPhone. No telefone, use **Partilhar → AirDrop**. Não precisa de ler códigos QR, abrir uma página web ou instalar outra aplicação no iPhone.

> [!WARNING]
> Este cliente de terceiros é experimental. A validação com um iPhone real ainda está por concluir. Requer o **Windows 11 x64** e um adaptador Wi-Fi PCI compatível da Intel, Realtek ou MediaTek. A ativação do AirDrop muda temporariamente o controlador. **O Wi-Fi, o Clash Party, o Ambiente de Trabalho Remoto e as transferências de ficheiros podem sofrer interrupções.** Leia o [aviso de instalação](../installer/Notice.pt-PT.txt) antes de continuar.

<p align="center">
  <img src="idle.pt-PT.png" width="45%" alt="FeiTou em espera" />
  <img src="invite.pt-PT.png" width="45%" alt="Confirmação da receção de dois vídeos" />
</p>

<p align="center"><sub>Demonstração offline com um dispositivo e um pedido simulados</sub></p>

## Mudar de idioma

Abra o menu com o ícone do globo no canto superior direito e escolha um dos dez idiomas. A alteração é imediata e fica guardada na sua conta do Windows. No primeiro arranque, o FeiTou usa o idioma de apresentação do Windows ou o inglês, se o idioma não estiver disponível. O instalador tem um seletor independente. O nome do computador apresentado no iPhone mantém-se.

## Verificação de compatibilidade integrada e atualização

O programa de instalação verifica automaticamente o computador sem instalar controladores nem alterar a ligação Wi-Fi durante a verificação. Selecione **Copiar resultados** ou **Repetir**. Após a instalação, selecione **Verificar** na janela principal do FeiTou. Não é necessária outra ferramenta.

Para atualizar, termine a sessão de transferência e clique em **Sair do FeiTou** no canto inferior direito da janela anterior. Se fechar apenas a janela, o FeiTou mantém-se ativo na área de notificação. Desinstale a versão anterior nas Definições do Windows e execute o programa de instalação completo da nova versão.

## Do iPhone para o computador

1. Ative o Wi-Fi e o Bluetooth nos dois dispositivos. Desative o Hotspot pessoal. No FeiTou, clique em **Ativar AirDrop** e aguarde até aparecer **Pronto a receber**.
2. Em Fotografias ou Ficheiros, toque em **Partilhar → AirDrop** e escolha o nome do computador que aparece no FeiTou.
3. Confirme o remetente e o número de ficheiros. Clique em **Aceitar e guardar**. Os ficheiros ficam em `%USERPROFILE%\Downloads\飞投接收`.

## Do computador para o iPhone

1. No iPhone, permita a receção por AirDrop de **Todas as pessoas durante 10 minutos** e mantenha o ecrã ligado. No computador, clique em **Ativar AirDrop**. Pode pesquisar antes de escolher ficheiros.
2. Em **Enviar para o iPhone**, a secção **Dispositivos de destino** está sempre visível. **Clique no nome do seu iPhone**, mesmo que seja o único dispositivo da lista. Se não aparecer, clique em **Atualizar**.
3. Arraste ficheiros para o FeiTou ou cole texto ou uma ligação. Clique em **Enviar** e aceite a transferência no iPhone. O texto simples é enviado num ficheiro UTF-8.

Selecione vários ficheiros com **Adicionar ficheiros** ou arraste-os de uma só vez ou por grupos. A lista mostra o total. Clique em **×** para remover um item ou em **Limpar lista** para remover todos. Os originais mantêm-se intactos.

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

- A instalação exige permissões de administrador. O programa de instalação deteta automaticamente os adaptadores Wi-Fi com base em 35 identificadores PCI. A compatibilidade depende também do controlador, do firmware e, em alguns modelos, do identificador do subsistema. A instalação é interrompida se não houver correspondências ou se houver vários candidatos. Os adaptadores Wi-Fi USB não são suportados.
- O instalador cria um certificado de assinatura de código, adiciona o certificado público aos arquivos locais de autoridades de certificação de raiz fidedignas e fabricantes fidedignos e elimina a chave privada após a assinatura. Instala também o controlador proxy WinAWDL, um serviço de sistema de arranque automático e duas regras de entrada da firewall restritas ao processo de receção e a endereços IPv6 de ligação local.
- Em espera, o Windows controla o adaptador e o iPhone não deteta o computador. Ao fechar a janela, o FeiTou fica na área de notificação. A aplicação tenta devolver o controlo ao Windows cerca de 5 segundos após a transferência ou ao fim de 4 minutos de inatividade. Para o fazer mais cedo, clique em **Parar e repor o Wi-Fi**.
- Se o Wi-Fi não voltar, saia do FeiTou e execute **FeiTou · Recuperação de emergência do Wi-Fi** no menu Iniciar. Esta ação desativa o serviço. Para desinstalar, abra «Aplicações instaladas» nas Definições do Windows.

## Desenvolvimento e testes

[Compilação e testes](../BUILD.md) · [Componentes e fontes](../THIRD_PARTY.md) · [Licença](../LICENSE)

O cliente usa C# e WPF, o serviço usa Rust e o componente Intel usa C++. Os testes locais em loopback IPv6 verificaram os valores SHA-256 de 17 vídeos simulados, o envio de texto em chinês no sentido inverso e a recusa de um pedido. Não avaliaram a ligação sem fios real, a mudança de controlador, a conversão de vídeos nem a recuperação da rede.

O FeiTou utiliza [nekodrop](https://github.com/zheznanohana/nekodrop) e outros componentes de código aberto. O cliente e as alterações locais estão disponíveis ao abrigo da GPL-2.0-only. Os restantes componentes mantêm as suas licenças. O FeiTou é independente da Apple e não tem certificação da empresa.
