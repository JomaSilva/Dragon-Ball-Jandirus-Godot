using Jandirus.Core.Appearance;
using Jandirus.Core.Races;
using Jandirus.Core.Skills;
using Jandirus.Core.World;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Jandirus.Net;

/// <summary>
/// Contrato de rede. Serializacao escrita a mao de proposito: cada pacote destes vai voar
/// dezenas de vezes por segundo por jogador, e byte a mais aqui e banda desperdicada.
/// </summary>
public static class Protocol
{
    public const int DefaultPort = 7777;

    /// <summary>
    /// A SENHA DE ENTRADA: diz "sou um cliente deste jogo", e so isso. Ela e o PRIMEIRO campo do pedido de
    /// conexao; logo depois vai a VERSAO do cliente, e e ela que o servidor compara -- ver `FioDaVersao`.
    /// </summary>
    public const string ConnectionKey = "jandirus";
    public const int TickHz = 30;                 // passo do servidor
    public const float TickSeconds = 1f / TickHz;

    /// <summary>Um tique do servidor em MILISSEGUNDOS (33,3). E a unidade da linha do tempo dos corpos remotos.</summary>
    public const double TickMs = 1000.0 / TickHz;

    // ============================ OS RELOGIOS DO FIO SAO RELOGIOS DE QUADRO ============================
    // Toda hora que viaja no fio (o `tempoMs` do input, o `servidorMs` do snapshot) e a SOMA DOS
    // DELTAS do motor em cada ponta: no cliente `RelogioDoServidor.AvancarQuadro` (o `delta` do
    // `_Process`), no servidor `_tickCount * TickMs + _accumulator` (o acumulador do tique). Nenhuma
    // delas e relogio de parede (`DateTimeOffset.UtcNow` salta com o NTP) nem o QueryPerformanceCounter.
    //
    // POR QUE NAO O QPC, que e o relogio "de verdade": a posicao do corpo local e integrada pelo
    // `delta` do motor, que o Godot SUAVIZA (`delta_smoothing`: a 60 fps ele diz 16,667 em todo
    // quadro enquanto o quadro real oscila 15-19 ms). Carimbar essa posicao com o QPC casava um
    // deslocamento parelho com uma hora aos trancos -- a primeira rodada da bancada de dois
    // processos mediu exatamente isso no fio: trechos de 50 ms e de 17 ms alternando, com a mesma
    // distancia em cada um. O relogio de quadro e o relogio EM QUE A POSICAO FOI CALCULADA, e o
    // desenho do outro lado tambem corre nele -- e o que o olho ve num monitor de 60 Hz.
    //
    // Os dois relogios de quadro derivam do tempo real em partes por mil; quem os alinha, e absorve
    // a deriva, e o `DeslocamentoDeRelogio`, em janela.
    // ==================================================================================================

    /// <summary>Canais do LiteNetLib. Estado que se repete vai por canal NAO confiavel: o proximo pacote conserta.</summary>
    public const byte ChannelReliable = 0;   // login, troca de zona, correcao
    public const byte ChannelState = 1;      // input e snapshot (sequenciado, sem reenvio)

    /// <summary>
    /// A VOZ, E SO ELA. Canal PROPRIO e nao confiavel -- ver <see cref="C2S.Voz"/>.
    ///
    /// ============================ POR QUE NAO CABIA NO <see cref="ChannelState"/> ============================
    /// Os dois sao nao confiaveis, entao a tentacao era reusar. Nao da: o `ChannelState` e
    /// **sequenciado**, e sequenciado quer dizer *"o pacote velho e descartado quando um novo ja passou"*.
    /// Isso e exatamente certo pro snapshot (a posicao de agora torna a de 33 ms atras inutil) e
    /// exatamente errado pra voz: dois quadros de voz seguidos sao dois PEDACOS DIFERENTES da mesma
    /// frase, e nenhum deles substitui o outro. Compartilhar o canal COMO `Sequenced` faria o snapshot
    /// comer silabas -- e so como `Sequenced`: ver logo abaixo o que o numero faz e o que ele nao faz.
    /// ======================================================================================================
    ///
    /// ============================ O QUE ESTE NUMERO FAZ DE VERDADE (LiteNetLib 1.3.1, MEDIDO) ============================
    /// A voz sai como `DeliveryMethod.Unreliable`, e **`Unreliable` nao e canalizado**: o `NetPeer.Send` nem
    /// cria canal pra ele -- o pacote vai com a propriedade `Unreliable`, cabecalho de 1 byte, SEM numero
    /// de canal no fio, e a outra ponta levanta o `NetworkReceiveEvent` com `channel = 0` seja qual for o
    /// numero que o remetente escreveu. Este `2` nunca viaja: ele documenta a intencao e protege o dia em
    /// que alguem trocar a entrega da voz por `Sequenced`. Hoje o que separa a voz do snapshot e o METODO.
    ///
    /// Por isso o tempo em que o servidor abriu 2 canais e o cliente 3 NAO derrubou quadro nenhum, e as
    /// bancadas `--vozviva` e `--vozdupla` -- dois processos de verdade, UDP em 127.0.0.1, inclusive o
    /// cliente do anfitriao, que disca em si mesmo -- ficaram verdes com razao: nao havia defeito no fio.
    /// A prova foi dois `NetManager` com 2 e 3 canais e um pacote por metodo de entrega no canal 2:
    ///   * `Unreliable`: chega nos dois sentidos, entregue como canal 0. Chega ate no "canal 7" com 3
    ///     abertos (o guarda do `Send` compara com `ChannelsCount * 4`); acima disso o `Send` engole calado.
    ///   * canalizado (`Sequenced` e os tres `Reliable*`) SAINDO da ponta que abre menos canais: o `Send`
    ///     LANCA `IndexOutOfRangeException` na thread de quem chamou -- no servidor, no meio do `_Process`.
    ///     Nao e descarte silencioso, e crash.
    ///   * canalizado CHEGANDO na ponta que abre menos canais: descartado calado (`ChannelId` fora do vetor
    ///     de canais), e o `Reliable*` nunca e confirmado -- a conexao nao cai por isso.
    ///   * a conexao sobe e fica de pe nos dois casos: o pedido de conexao nao carrega `ChannelsCount`,
    ///     entao nao ha negociacao pra falhar.
    /// ==================================================================================================================
    ///
    /// **AS DUAS PONTAS TEM QUE SUBIR JUNTAS** mesmo assim: `ChannelsCount` e do `NetManager` e vale por
    /// conexao, e o dia em que este canal levar algo canalizado e o dia em que a contagem menor vira
    /// excecao. As duas leem <see cref="TotalDeCanais"/>.
    /// </summary>
    public const byte ChannelVoz = 2;

    /// <summary>Quantos canais o `NetManager` das DUAS pontas abre. Ver <see cref="ChannelVoz"/>.</summary>
    public const byte TotalDeCanais = 3;

    /// <summary>
    /// A ENTRADA TEM TRES PASSOS, e nessa ordem: entrar na CONTA, escolher (ou criar) o
    /// PERSONAGEM, e so entao pisar no mundo.
    ///
    /// O modelo e o do Project Zomboid: nao ha conta global -- em cada servidor voce tem um
    /// perfil, e nele cabem tres personagens. Por isso a criacao acontece DEPOIS de conectar:
    /// so o servidor sabe quais slots ja estao ocupados.
    /// </summary>
    public enum C2S : byte
    {
        Login = 1,         // conta + senha
        InputState = 2,    // posicao que o CLIENTE calculou + direcao + se esta andando (layout em `InputCorrendo`)
        Ping = 3,
        Activity = 4,      // "estou treinando / meditando" -- quem paga o BP e o servidor
        Action = 5,        // golpear: tipo do golpe + zona mirada. Quem resolve e o servidor
        PickSlot = 6,      // "quero jogar com o personagem do slot N"
        CreateChar = 7,    // "o slot N esta vazio: cria este personagem nele"
        Guard = 8,         // guarda erguida / baixada
        Aim = 9,           // zona do corpo que estou mirando
        Lethal = 10,       // o `murderToggle`: lutar pra valer ou nao
        Chat = 11,         // falar: canal + texto. Quem decide quem ouve e o servidor
        Alvo = 12,         // "e nele que eu estou mirando" (0 = solta o alvo)
        Aprender = 13,     // "quero comprar esta skill" (typepath)
        Transformar = 14,  // subir (1) ou descer (0) a escada de transformacao
        Habilidade = 15,   // usar uma habilidade ativa, por id ("regenerar", ...); corpo no `Net/FioDaHabilidade.cs` (pedido 312: ate 256)
        Cargo = 16,        // "" = me manda a lista de cargos; senao = reivindico este
        Tech = 17,         // tecnologia: comando + argumento ("construir", "Research_Station")
        Estilo = 18,       // trocar de estilo de luta ("" ou "-" = soltar a postura)
        Carregar = 19,     // segurando C: reunindo energia (1) ou soltou (0)
        Zanzoken = 20,     // "quero piscar pra este ponto" -- duplo clique no chao

        /// <summary>
        /// O CANAL DOS VERBS: comando + argumento, como o <see cref="Tech"/> ja fazia pra
        /// tecnologia.
        ///
        /// UM CANAL PRA TODOS de proposito. O original tinha 91 verbs so na aba "Other" e mais 90
        /// na de admin; um byte de opcode por verb encheria o enum e obrigaria a mexer no protocolo
        /// a cada verb novo. Aqui o verb novo e uma linha no `switch` do servidor e uma no registro
        /// do cliente -- o contrato de rede nao muda.
        ///
        /// QUEM AUTORIZA E O SERVIDOR, sempre. O cliente so esconde os botoes de admin de quem nao
        /// e admin; o `switch` do servidor confere de novo, porque esconder botao nao e permissao.
        /// </summary>
        Verbo = 21,

        /// <summary>
        /// A TECLA DO QUICK TIME EVENT do ZanzoClash: um byte com a letra que o jogador apertou.
        ///
        /// Vai CRU, sem "eu acertei": quem confere se a letra bate com a pedida e o servidor, que
        /// e quem sorteou. Um cliente que mandasse "acertei" venceria todo embate.
        /// </summary>
        ClashTecla = 22,

        /// <summary>
        /// APAGAR O PERSONAGEM DE UM SLOT: numero do slot + o NOME digitado a mao.
        ///
        /// ============================ POR QUE O NOME VIAJA JUNTO ============================
        /// Um "tem certeza? [sim]" nao protege nada: quem esta com o dedo no botao clica nos dois.
        /// Digitar o nome do personagem obriga a LER qual deles vai morrer -- e e a unica defesa
        /// que funciona contra apagar o slot errado, que aqui e uma perda que nao volta.
        ///
        /// A conferencia e do SERVIDOR e nao da tela. O cliente pode ate mostrar o campo, mas quem
        /// decide se o nome bate e quem tem o save na mao; senao bastaria mandar o pacote na mao
        /// pra pular a trava inteira.
        /// ===================================================================================
        /// </summary>
        DeleteChar = 23,

        /// <summary>
        /// UM QUADRO DE VOZ SAINDO DA MINHA BOCA: `ushort seq` + `byte n` + n bytes de Opus.
        ///
        /// ============================ NAO HA "PRA QUEM" NESTE PACOTE ============================
        /// E a metade mais importante do desenho. O cliente diz *"estou falando"* e nada mais -- quem
        /// ouve **e uma decisao que ele nunca toma**. Um campo de destino aqui (ainda que "so pra a
        /// zona") seria a porta pra um cliente modificado escolher a mesa ao lado, e nao ha conferencia
        /// no servidor que valha mais do que simplesmente nao existir o campo.
        /// ====================================================================================
        ///
        /// Vai no <see cref="ChannelVoz"/>, **nao confiavel**: quadro de voz perdido se JOGA FORA.
        /// Retransmitir voz e pior que perde-la -- o quadro atrasado chega depois do proximo e trava a
        /// fila inteira atras dele. O servidor recusa em silencio o que passar do teto (ver
        /// <see cref="Core.Social.VozLocal.Torneira"/>).
        /// </summary>
        Voz = 24,

        /// <summary>
        /// UM QUADRO DE VOZ SAINDO PELO RADIO DO SCOUTER: `ushort seq` + `byte n` + n bytes de Opus -- o mesmo
        /// corpo do <see cref="Voz"/>, escrito e lido por <see cref="FioDoRadio"/>.
        ///
        /// OPCODE PROPRIO, e nao um byte de "canal" a mais no <see cref="Voz"/>: a rota e POR QUADRO (segurar a
        /// tecla do radio, a de voz ou as duas), e cada rota tem a propria sequencia e a propria torneira no
        /// servidor -- ver o cabecalho do `GameServer.Radio.cs`. Como la, NAO HA "PRA QUEM" nem "em que
        /// frequencia" no pacote: o servidor le a frequencia da ficha de quem fala e decide quem ouve.
        /// </summary>
        VozDeRadio = 26,

        /// <summary>
        /// ERGUER OU DESMANCHAR UM BLOCO (parede, piso, porta): `byte acao` (<see cref="BlocoErguer"/> ou
        /// <see cref="BlocoDesmanchar"/>), `ushort cx`, `ushort cy`, `ushort numero` (a posicao no
        /// `blocos.json`, que as duas pontas leem) e `string senha` (so vale pra porta; vazia = sem senha).
        ///
        /// PACOTE PROPRIO, e nao o canal de verbos: arrastar o mouse manda uma duzia destes por segundo, e
        /// o canal de tecnologia responde a cada comando reenviando o catalogo inteiro.
        ///
        /// SO A CELULA VIAJA. De onde o corpo esta, se ele alcanca, se o chao aceita e de quem e o que ja
        /// esta la sao perguntas do servidor (`GameServer.Blocos.cs`) -- o fantasma do cliente faz as
        /// mesmas (`RegrasDeBloco`) so pra o jogador nao clicar as cegas.
        /// </summary>
        Bloco = 25,

        /// <summary>
        /// A TECLA DO TREINO FOCADO: um byte com a letra (W, A, S ou D). Vai crua, como o
        /// <see cref="ClashTecla"/>. Quem sorteou a letra e quem diz se ela bate e o servidor --
        /// um byte de "acertei" seria o cliente ditando o ganho.
        /// </summary>
        // (2026-12-17, o pedido 420) So na sala dos robos vem mais um int com a rodada da tecla.
        TreinoTecla = 27,

        /// <summary>
        /// O ESPACO DA MEDITACAO FOCADA. Sem payload: a hora em que o pacote chega e o que o
        /// servidor julga, com a folga de latencia da regra. Nao ha "acertei" neste pacote.
        /// </summary>
        RespiracaoTecla = 28,

        /// <summary>(2026-12-20, o pedido 476) G liga ou desliga o visor. Bool ligado, uint geracao. So o servidor decide os alvos.</summary>
        VisorScouter = 29,
    }

    /// <summary>As duas acoes do <see cref="C2S.Bloco"/>.</summary>
    public const byte BlocoErguer = 0, BlocoDesmanchar = 1;

    /// <summary>
    /// OS QUATRO MODOS DO <see cref="S2C.Blocos"/>, no primeiro byte depois do opcode.
    ///
    /// `Retrato`: todos os blocos de uma zona, pra quem chega nela (`ulong zona`, `int n`, n x bloco).
    ///            E estado: o cliente o guarda com a zona e so o aplica quando o chao dela estiver montado.
    /// `Posto`:   um bloco subiu (ou trocou) -- um bloco.
    /// `Tirado`:  um bloco saiu (`ushort cx, cy`, `bool derrubado`): desmanchado pelo dono, ou derrubado.
    /// `Porta`:   uma porta erguida abriu, fechou ou trocou de senha -- um bloco.
    ///
    /// UM BLOCO NO FIO: `ushort cx`, `ushort cy`, `ushort numero`, `byte marcas`. As MARCAS SAO DE QUEM
    /// RECEBE (<see cref="BlocoMeu"/> e <see cref="BlocoSeiASenha"/> mudam de jogador pra jogador), e
    /// por isso o pacote e montado por destinatario. A SENHA NUNCA VIAJA pro cliente.
    /// </summary>
    public const byte BlocosRetrato = 0, BlocosPosto = 1, BlocosTirado = 2, BlocosPorta = 3;

    /// <summary>As marcas de um bloco no fio. Ver <see cref="BlocosRetrato"/>.</summary>
    public const byte BlocoMeu = 1, BlocoTrancado = 2, BlocoAberto = 4, BlocoSeiASenha = 8;

    /// <summary>
    /// OS TRES MODOS DO <see cref="S2C.Rochas"/>, no primeiro byte depois do opcode. Os tres levam a ZONA
    /// (`ulong`) logo em seguida: a tela so aplica o que e do chao que ela tem montado.
    ///
    /// `Retrato`: todas as rochas de minerio de pe numa zona, pra quem chega nela (`ushort n`, n x
    ///            (`ushort cx`, `ushort cy`)). SUBSTITUI a lista, e sai sempre -- vazio fora de planeta.
    /// `Nasceu`:  uma rocha brotou (`ushort cx`, `ushort cy`).
    /// `Sumiu`:   uma rocha foi colhida (`ushort cx`, `ushort cy`).
    /// </summary>
    public const byte RochasRetrato = 0, RochasNasceu = 1, RochasSumiu = 2;

    /// <summary>
    /// QUANTO CABE NO ARGUMENTO DE UM VERB.
    ///
    /// Era 48, herdado do canal de tecnologia -- onde o argumento e um typepath curto. Mas o painel
    /// de admin manda TEXTO por aqui (o aviso ao servidor, a mensagem particular), e
    /// <c>NetDataReader.GetString(max)</c> NAO TRUNCA: acima do limite devolve string VAZIA.
    ///
    /// O efeito era pior do que um corte: o admin escrevia um aviso de sessenta letras, a caixa se
    /// limpava, o servidor lia "" e respondia "escreva o aviso antes". O texto sumia e a mensagem
    /// ainda dizia que ele nao tinha escrito nada.
    /// </summary>
    public const int MaxArgDeVerbo = 256;

    /// <summary>
    /// OS CANAIS DE FALA, com os MESMOS NUMEROS do `sayType()` do BYOND.
    ///
    /// Nao e capricho: o original tem seis modos e cada um com um alcance proprio, e manter a
    /// numeracao deixa a comparacao com `Talking.dm` direta -- quem for conferir se o alcance
    /// do sussurro esta certo abre o `if(2)` de la e o `Sussurro` daqui.
    ///
    /// <see cref="Sistema"/> nao existe no original: e o canal em que o proprio cliente escreve o
    /// que so interessa a quem esta jogando ("zona carregada", "sem Ki pro dash"). Fica fora da
    /// faixa 1-6 de proposito. Ele TAMBEM viaja, ao contrario do que dizia esta linha: o `Avisar`
    /// do servidor manda por ele, com autor vazio, o recado pessoal de uma pessoa so.
    ///
    /// ============================ O TEXTO NUNCA VEM COM O NOME DE QUEM FALA ============================
    /// O autor viaja no proprio pacote (`S2C.Chat` = canal + autor + texto + boca) e quem monta a frase e o
    /// cliente -- "Fulano diz, '...'", "* Fulano faz X". Um `Falar(pl, Emote, $"{pl.Name} faz X")`
    /// sai na tela como "* Fulano Fulano faz X", e foi assim que quatro tecnicas do G4 ficaram
    /// (rasgo, ponto cronico x2, sugar vida). O balao sobre a cabeca deixou isso pior ainda: la o
    /// nome nao aparece nenhuma vez, porque o desenho ja aponta pra pessoa.
    ///
    /// Regra: `Emote` recebe o predicado SEM sujeito ("rasga o ar e desaparece dentro dele.").
    /// ==============================================================================================
    /// </summary>
    public enum Fala : byte
    {
        Ooc = 1,        // global, fora do personagem
        Sussurro = 2,   // 2 tiles ouvem o que foi dito; o resto so ve que alguem sussurrou
        Diz = 3,        // a fala normal. Com "!" vira grito e o alcance cresce
        Pensa = 4,      // "Fulano pensa consigo mesmo, '...'"
        Emote = 5,      // *Fulano faz alguma coisa*
        Looc = 6,       // fora do personagem, mas so pra quem esta perto
        Sistema = 200,  // o recado do servidor (`Avisar`) e as linhas que o proprio cliente escreve; o jogador nao fala nele
        // (2026-10-15) OS AVISOS COM COR PROPRIA -- dono: *"aviso de raiva, zenkai etc deveriam ter cor propria no chat pra
        // ficar facil de ver"*. Sao recados do servidor como o `Sistema` (moram na aba Sistema), so que pintados.
        AvisoDeRaiva = 201,
        AvisoDeZenkai = 202,
        // (2026-11-01, o pedido 216) O AVISO URGENTE -- o dono: *"o player deus da destruição recebe um aviso urgente q alguem ta matando um
        // kaioshin"*. Vermelho no chat e um cartao na tela (`AvisoUrgenteNaTela`). Ver `GameServer.VidaLigada.cs`.
        AvisoUrgente = 203,
        // (2026-12-10, o pedido 364) O AVISO DO AQUECIDO -- o dono: *"o jogo avisa com uma cor amarela no chat q ele esta aquecido"*. Mora na
        // aba Sistema; a cor e a `Chat.CorDoAquecimento`. Ver `AquecimentoDoTreino`.
        AvisoDeAquecimento = 204,
        // (2026-12-11, o pedido 373) O ANUNCIO DO ADMIN -- o dono: *"faca com q announcement de adm apareca no meio da tela dos jogadores e
        // nao so no chat"*. Vermelho e grande no chat (`Chat.CorDoAnuncio`), na aba Sistema, e a tela do meio com o video e o som do anuncio
        // (`AnuncioNaTela`). So o anuncio do admin fala nele: o `/announce`, o cartao "Aviso ao servidor" e o `anunciar` do terminal.
        AnuncioDoAdmin = 205,
    }

    /// <summary>
    /// (2026-10-22) A MARCA DA FALA, o ultimo byte do <see cref="S2C.Chat"/>: de onde a frase veio. Existe pela lingua do
    /// jogo (`Client/Idioma.cs`): quem joga em ingles le o grito da raiva, o emote do golpe e a fala do NPC em ingles --
    /// mesmo que quem gritou jogue em portugues -- e le o que uma PESSOA digitou exatamente como ela digitou. Quem sabe a
    /// diferenca e o servidor, que e quem escreve a frase automatica (`GameServer.Falar`, parametro `digitada`).
    /// </summary>
    public const byte MarcaDeFalaAutomatica = 1;

    /// <summary>...e o autor e NPC do mundo: o nome dele ("Lobo", "Rei Vegeta") e texto do jogo, e se traduz tambem.</summary>
    public const byte MarcaDeAutorNpc = 2;

    /// <summary>
    /// As zonas do corpo que da pra mirar. A zona nao GARANTE o membro -- so pesa o sorteio a
    /// favor dele (ver <see cref="Jandirus.Core.Combat.Body.Sortear"/>).
    /// </summary>
    /// (A SEXTA, "rabo", e de 2026-10-12: mira o rabo de quem tem um -- ver `Body.Sortear`. No fim da lista, pra os
    /// indices que ja viajavam no fio nao mudarem.)
    public static readonly string[] Zonas = ["", "cabeca", "torso", "abdomen", "bracos", "pernas", Jandirus.Core.Combat.Body.ZonaDoRabo];

    public static string ZonaDe(byte i) => i < Zonas.Length ? Zonas[i] : "";

    /// <summary>
    /// A POSE que os outros veem. Cabe em 3 bits dentro do byte que ja carregava direcao e
    /// "andando" -- entao mostrar todo mundo socando e meditando custa ZERO byte a mais por
    /// jogador por tick.
    ///
    /// ============================ POR QUE `Nadando` E POSE, E NAO UM BIT ============================
    /// Nadar precisava viajar (quem esta do lado tem que ver a pose de voo e NAO ver sombra nenhuma),
    /// e o segundo byte de flags do <see cref="EntityState"/> fechou no `BitNaveGrande` -- o proprio
    /// comentario de la diz que espremer mais um seria errado. Aqui havia espaco de graca: o campo ja
    /// tem 3 bits e usava 0..5.
    ///
    /// E DIZER A COISA CERTA sai mais barato do que o bit diria: nadar **e** uma pose (o DM faz
    /// literalmente `icon_state = "Flight"`, `Swim.dm:17`), e nao um modificador de voo -- o corpo
    /// nao sobe, nao muda de andar e nao ganha altura no fio. Um bit ao lado de `Voando` teria
    /// convidado exatamente a leitura errada.
    ///
    /// O QUE ELA NAO E: a fonte do MODO DE TRAVESSIA. Socar nadando devolve `Atacando` (o ataque vem
    /// antes no `ServerPlayer.Pose`), e quem lesse o modo daqui veria o corpo "parar de nadar" a cada
    /// soco -- no meio do lago. Quem carrega o modo pro dono do corpo e o bit de nado do
    /// <see cref="SheetState"/>, que e continuo. Ver `SheetState.Nadando`.
    /// =============================================================================================
    ///
    /// ============================ E COM O `Canalizando` O CAMPO FECHOU ============================
    /// 3 bits sao 8 valores e o 7 era o ultimo. Quem precisar do NONO estado de corpo nao tem onde
    /// entrar, e a saida honesta e a mesma que o `BitNaveGrande` ja escreveu no outro byte: **um
    /// campo novo, opcional, pago so por quem o usa** -- exatamente como o <see cref="EntityState.Altitude"/>
    /// (so vai no fio com `Voando` ligado) e como o <see cref="EntityState.Canal"/> que este valor
    /// acabou de trazer (so vai no fio com esta pose de pe).
    /// ==========================================================================================
    /// </summary>
    public enum Pose : byte
    {
        Normal = 0, Treinando = 1, Meditando = 2, Atacando = 3, Voando = 4, Nocauteado = 5,
        Nadando = 6,

        /// <summary>
        /// ESTE CORPO ESTA COM UM CANAL DE KI DE PE -- reunindo energia pra um raio, ou com o raio
        /// saindo da mao.
        ///
        /// ============================ E POSE PORQUE E ESTADO, E NAO EVENTO ============================
        /// O pedido do dono foi literal: *"ao SOLTAR o sprite ficava na ANIMACAO DE SOCO pra DIRECAO
        /// q o beam esta sendo jogado, e ele so voltaria a posicao de IDLE quando ele PARASSE DE USAR
        /// O BEAM"*. Um raio sustentado dura segundos; a `Atacando`, que e um PRAZO
        /// (<see cref="AttackPoseMs"/>), acabaria sozinha e devolveria o corpo ao idle com o feixe
        /// ainda saindo da mao.
        ///
        /// E o DM diz a mesma coisa pelo avesso: `usr.icon_state = "Blast"` e escrito UMA vez, no
        /// instante do `beaming = 1` (`beams.dm:280` e as nove irmas), e a unica linha que o apaga e
        /// o `icon_state = ""` que ABRE o `stopbeaming()` (`beams.dm:212-213`). Nao ha prazo nenhum
        /// no meio -- a pose e a vida do canal.
        /// ===========================================================================================
        ///
        /// ============================ UM VALOR PRAS DUAS FASES, E A FASE VEM DE FORA ============================
        /// Carregar e atirar sao DESENHOS DIFERENTES no original -- carregando o corpo fica no idle e
        /// ganha um overlay (`addchargeoverlay()`, `beams.dm:300`), e so ao soltar e que o corpo muda
        /// de pose. Mas sao o MESMO ESTADO (o `CanalDeKi` do servidor, uma entrada so em `_canais`), e
        /// gastar os dois ultimos valores do enum pra dizer "o mesmo estado em duas fases" teria
        /// fechado o campo por uma diferenca que e de DESENHO.
        ///
        /// Entao a fase (e o desenho da carga) viajam no <see cref="EntityState.Canal"/>, que so
        /// existe no fio enquanto esta pose esta de pe. Ver la.
        /// ===================================================================================================
        /// </summary>
        Canalizando = 7,

        // (Ensaio 480) Nos tres bits de pose viaja como Normal. O bit da guarda fica na ocupacao estendida.
        Bloqueando = 8,
    }

    /// <summary>
    /// OS DECALQUES DE CHAO -- marcas que o mundo ganha e perde. Ver `Client/Decalques.cs`.
    ///
    /// Sao SEIS coisas diferentes num sistema so porque, do ponto de vista do desenho, elas sao a
    /// MESMA coisa: um sprite no chao, atras dos corpos, com prazo de validade. Ter seis sistemas
    /// paralelos daria seis tetos de efeito pra calibrar e seis lugares pra esquecer de apagar.
    /// </summary>
    public enum Decal : byte
    {
        /// <summary>`craterseries` estado "crater": o sulco do meio do arrasto.</summary>
        Sulco = 0,
        /// <summary>`craterseries` estado "begin": as pontas do sulco (comeco e fim).</summary>
        SulcoPonta = 1,
        /// <summary>`Craters` estado "small crater": a cratera do fim, que CRESCE.</summary>
        Cratera = 2,
        /// <summary>`Dust Cloud 2018`: a fumaca que sobe da cratera.</summary>
        Fumaca = 3,
        /// <summary>`Damaged Ground`: terra revirada em volta do que caiu.</summary>
        ChaoDanificado = 4,
        /// <summary>`KiWater` (NS/EW): a agua se afastando de quem passa por cima.</summary>
        Agua = 5,
        /// <summary>`Blood spray`: respingo em volta de quem esta se acabando.</summary>
        Sangue = 6,
        /// <summary>
        /// `big crater`: a cratera GRANDE, das transformacoes que nascem da RAIVA.
        ///
        /// E outro TIPO e nao um parametro da <see cref="Cratera"/> porque tudo difere: a folha
        /// (96x96 contra o recorte `small_crater`), a escala final e o prazo. Ver `Decalques`.
        /// </summary>
        CrateraGrande = 7,
        /// <summary>
        /// `Body Parts Bloody`: O MEMBRO ARRANCADO, caido no chao.
        ///
        /// ============================ POR QUE ELE E UM DECALQUE ============================
        /// No BYOND a peca e um OBJETO de verdade (`/obj/bodyparts`, `mobparts.dm:328-477`): da pra
        /// pegar, largar e ate comer (`Eat`, `:383-393`, 20 de nutricao). Aqui ela e desenho, e a
        /// diferenca esta assumida: este porte nao tem item-no-chao nenhum -- `Core/Items` so tem
        /// inventario, e ate colher uma maca poe o item direto na mochila sem passar pelo mundo.
        /// Fazer o braco pegavel seria inventar um sistema de objeto solto com dono no servidor pra
        /// atender um caso; o pedido do dono foi "SPAWNAR NO CHAO o icon", que e o que isto faz.
        ///
        /// Se a peca precisar virar comida um dia, ela sai daqui e vira item -- e nao se acrescenta
        /// "pegavel" a um decalque, que e chao por definicao.
        /// ==================================================================================
        ///
        /// ============================ MAS ELE NAO E MAIS SO UM EVENTO ============================
        /// Ser decalque no CLIENTE nao obriga a ser efemero no SERVIDOR. Este pacote continua sendo o
        /// instante da queda, pra quem esta na zona; o que mudou e que o servidor passou a GUARDAR a
        /// peca pelos 600 s do DM (`Core.Combat.PecaNoChao`) e a reapresenta-la a quem entra na zona
        /// pelo <see cref="S2C.Pecas"/> -- como faz com o cenario derrubado. Sem isso, quem chegava
        /// depois do golpe nunca via o braco, e o dono leu isso como "a peca nao spawna".
        /// ========================================================================================
        ///
        /// UNICO TIPO COM CARGA: leva um byte a mais no fio (`Core.Combat.PecaDeCorpo`),
        /// porque cabeca, braco e visceras sao recortes diferentes da MESMA folha. Ver
        /// `GameServer.MandarDecalque`.
        /// </summary>
        Membro = 8,

        /// <summary>
        /// (v0.3.0) A CRATERA ENORME -- a da Genkidama (`Projetil.Colossal`). O dono: *"explodir no final e ter uma cratera
        /// ENORME"*. A mesma folha da <see cref="CrateraGrande"/> (`big crater`), aberta muito mais e por mais tempo. Ver
        /// `Client/Decalques`.
        /// </summary>
        CrateraEnorme = 9,

        /// <summary>
        /// (2026-10-18) A CRATERA DO POD que pousa vindo do espaco -- o dono: *"e a pod quando pousa faz uma cratera grande"*. A folha da
        /// <see cref="CrateraGrande"/> (`big crater`), aberta mais que ela. E o unico decalque que tambem SOA e SACODE a tela ao ser plantado
        /// (`World.EstrondoDoPod`). Ver `GameServer.PousoDaNave.cs`.
        /// </summary>
        CrateraDoPod = 10,
    }

    /// <summary>
    /// (2026-10-26) AS MARCAS DE DESTRUICAO DO CENARIO: as quatro crateras e a trilha (o sulco e as pontas dele). O dono:
    /// *"Faca destruicao de cenario como crateras e trilhas de destruicao permanecerem por mt mais tempo, podendo ser 1 dia ingame"*. Elas ficam UM DIA DO JOGO no chao
    /// (`Core.Combat.MarcasNoChao.MsNoChao`), o servidor as GUARDA e as reapresenta a quem chega na zona (<see cref="S2C.Marcas"/>), e o
    /// cliente as segura numa fila propria, que a poeira de uma briga nao despeja (`Client/Decalques`).
    ///
    /// O QUE FICA DE FORA, e por que: a FUMACA, o SANGUE e a AGUA sao o instante (a nuvem do impacto, o respingo, a onda), e nao o
    /// estrago; o MEMBRO tem o prazo dele (os 600 s do DM, pelo <see cref="S2C.Pecas"/>); e o CHAO DANIFICADO ja e permanente (ate o
    /// mapa recarregar).
    /// </summary>
    public static bool MarcaDeDestruicao(Decal t) =>
        t is Decal.Sulco or Decal.SulcoPonta or Decal.Cratera or Decal.CrateraGrande or Decal.CrateraEnorme or Decal.CrateraDoPod;

    /// <summary>
    /// Quanto tempo a pose de soco fica no ar, quando o servidor ainda nao disse outra coisa.
    ///
    /// E so um DEFAULT de partida: a cadencia de verdade vem na ficha (<see cref="SheetState.SocoMs"/>),
    /// porque ela depende do `Eactspeed` -- carregar Ki deixa o personagem batendo mais rapido,
    /// e a animacao tem que acompanhar. 240 ms e a cadencia de um soco leve com stat inicial.
    /// </summary>
    public const int AttackPoseMs = 240;

    /// <summary>
    /// (v0.3.0) QUANTO DURA A VOLTA DO SPIN ATTACK: as quatro direcoes, um quarto de volta a cada 100 ms. O servidor segura a
    /// pose de golpe por isso (`AtaqueAte`) e o cliente gira o desenho por isso (`CharacterVisual.Girar`) -- um numero so pras
    /// duas pontas. Ver <see cref="GestoDoCorpo.Giro"/>.
    /// </summary>
    public const int GiroMs = 400;

    /// <summary>
    /// Bits do byte de input. Direcao ocupa 0-1; 0x40 e "estou correndo" e 0x80 e "estou
    /// andando". Correr e um PEDIDO: o servidor so concede enquanto houver Ki (ver
    /// `GameServer.Input`), entao afirmar aqui nao da velocidade de graca.
    ///
    /// ============================ O LAYOUT DO `C2S.InputState` ============================
    ///     seq (uint) · tempoMs (uint) · pos (2 floats) · flags (este byte)
    ///
    /// `tempoMs` e o relogio de QUADRO do cliente (`RelogioDoServidor.AgoraLocalMs`) no instante em
    /// que a posicao valia -- ver "os relogios do fio sao relogios de quadro", logo acima de
    /// <see cref="TickMs"/>. Ele nao dita nada no servidor (o dt do passo continua sendo medido la, senao "passou 1 minuto"
    /// viraria teleporte aprovado): ele so serve pra CARIMBAR a posicao aceita com a hora em que
    /// ela era verdade, e e esse carimbo que viaja de volta no snapshot como `EntityState.IdadeMs`.
    ///
    /// **OS FLAGS FICAM POR ULTIMO**, e isso e contrato: a bancada da mudez le o byte final do
    /// pacote cru (`RoboDeMudez`, `p[^1]`). Campo novo entra ANTES deles.
    /// ====================================================================================
    /// </summary>
    public const byte InputCorrendo = 0x40;
    public const byte InputAndando = 0x80;

    /// <summary>
    /// OS TRES MODOS DO <see cref="S2C.Cenario"/>, no primeiro byte depois do opcode.
    ///
    /// `Celula`: uma celula que ACABOU de cair (`ushort cx, cy`) -- quem esta na zona ve a poeira.
    /// `Limpar`: um admin refez o cenario de uma zona (`ulong zona`) -- vai pra todo mundo.
    /// `Retrato`: o estrago INTEIRO de uma zona, pra quem chega nela (`ulong zona`, `int n`, n x
    /// `ushort cx, cy`). E estado, nao acontecimento: o cliente o aplica sem poeira, e so quando o
    /// chao daquela zona estiver montado.
    /// </summary>
    public const byte CenarioCelula = 0, CenarioLimpar = 1, CenarioRetrato = 2;

    /// <summary>
    /// OS CINCO MODOS DO <see cref="S2C.Lenha"/>, no primeiro byte depois do opcode.
    ///
    /// `Retrato`: a lenha de uma zona, pra quem chega nela (`ulong zona`; `int n`, n x arvore -- as que
    ///            REBROTARAM; `int m`, m x arvore -- os TOCOS a vista). E estado, como o retrato do cenario: o
    ///            cliente o guarda com a zona e so o aplica quando o chao dela estiver montado. Sai sempre, mesmo
    ///            vazio.
    /// `Brotou`:  uma arvore voltou a ficar de pe agora -- uma arvore.
    /// `Caiu`:    a rebrota de uma celula saiu (`ushort cx, cy`, `bool derrubada`): derrubada (quem esta na zona
    ///            ve a poeira), ou so deixou de existir (o admin refez o cenario).
    /// `Toco`:    ficou um toco nesta celula -- uma arvore (a celula e o tile DA ARVORE QUE CAIU: e dele que o
    ///            cliente tira o desenho do toco).
    /// `SemToco`: o toco desta celula saiu (`ushort cx, cy`): a arvore rebrotou, ou construiram em cima.
    ///
    /// UMA ARVORE NO FIO: `ushort cx`, `ushort cy` e o tile com que ela se desenha -- `ushort fonte`,
    /// `ushort ax`, `ushort ay` (<see cref="Jandirus.Core.World.TileDeArvore"/>): a fonte do `tileset.tres` e o
    /// quadro do atlas, que sao os mesmos nas duas pontas. O cliente so repete o tile numa camada dele.
    /// </summary>
    public const byte LenhaRetrato = 0, LenhaBrotou = 1, LenhaCaiu = 2, LenhaToco = 3, LenhaSemToco = 4;

    /// <summary>
    /// SUBIR e DESCER voando -- dois dos quatro bits que sobravam neste byte.
    ///
    /// Vem no INPUT e nao pelo canal de habilidade porque altitude e continua: e "estou segurando
    /// espaco agora", igual a "estou andando", e nao um comando que acontece uma vez. Mandar por
    /// `Habilidade` obrigaria a inventar um "parei de subir" e a torcer pra ele nao se perder --
    /// aqui a ausencia do bit JA e o parar.
    /// </summary>
    public const byte InputSubir = 0x04;
    public const byte InputDescer = 0x08;

    /// <summary>Os golpes de melee. O `tipo` da conta de dano/cadencia sai daqui.</summary>
    public enum Golpe : byte { Leve = 0, Pesado = 1 }

    /// <summary>
    /// (2026-12-22, o pedido 481) SOCO E CHUTE SE REVEZAM AO ACASO, e todas as telas veem o mesmo golpe. O dono: *"soco e chute vao ficar
    /// revesando de forma aleatoria no combate"*. O corpo novo tem quatro golpes desenhados (0 soco, 1 soco de esquerda, 2 chute, 3 chute de
    /// esquerda) e nunca repete o que acabou de dar. Quem sorteia e quem golpeia: o jogador na tecla (vai nos bits 4 e 5 do `C2S.Action`), o
    /// servidor pelos NPCs e pelas tecnicas. Dali o numero viaja no relato (<see cref="HitEvent.Golpe"/>) e ninguem sorteia de novo. A folha
    /// antiga nao tem chute, e nela os quatro sao o mesmo soco. Quem perdeu um membro nao golpeia com ele (sem nenhum dos quatro, soca o ar).
    /// </summary>
    public static byte ProximoGolpe(int anterior, Jandirus.Core.Combat.MascaraDeFeridas.Membro faltam = default)
    {
        Span<byte> pode = stackalloc byte[4];
        int n = 0;
        bool Tem(int golpe) => (faltam & MembroDoGolpe(golpe)) == 0;
        for (byte g = 0; g < 4; g++) if (g != anterior && Tem(g)) pode[n++] = g;
        return n > 0 ? pode[Random.Shared.Next(n)] : (byte)(Tem(anterior) ? anterior : 0);
    }

    /// <summary>(2026-12-22, o pedido 481) O membro que da cada um dos quatro golpes.</summary>
    public static Jandirus.Core.Combat.MascaraDeFeridas.Membro MembroDoGolpe(int golpe) => golpe switch
    {
        1 => Jandirus.Core.Combat.MascaraDeFeridas.Membro.BracoEsq,
        2 => Jandirus.Core.Combat.MascaraDeFeridas.Membro.PernaDir,
        3 => Jandirus.Core.Combat.MascaraDeFeridas.Membro.PernaEsq,
        _ => Jandirus.Core.Combat.MascaraDeFeridas.Membro.BracoDir,
    };

    /// <summary>Peso de cada golpe na conta: soma no dano e multiplica a espera.</summary>
    public static double PesoDoGolpe(Golpe g) => g == Golpe.Pesado ? 3 : 1;

    /// <summary>
    /// O que o personagem esta fazendo. O cliente so DECLARA; quem roda a conta de ganho e
    /// paga o BP e o servidor -- senao bastaria mandar "estou treinando" mil vezes por
    /// segundo pra ficar forte.
    ///
    /// `Minerando` (dono, 2026-10-10: *"ao estar mineirando e igual meditacao"*) entrou aqui por isso mesmo: e
    /// a terceira coisa que o corpo faz PARADO, cai andando como as outras duas, e quem decide se ela comeca
    /// (ha o que minerar aqui?) e quanto rende e o servidor -- ver `GameServer.Recursos.cs`.
    /// </summary>
    public enum Activity : byte { Parado = 0, Treinando = 1, Meditando = 2, Minerando = 3 }

    public enum S2C : byte
    {
        JoinAccepted = 1,  // id, zona (hash + descricao), seed pra geracao, ponto de spawn
        JoinRejected = 2,  // serve tambem pra recusar login e criacao de personagem
        SlotList = 10,     // os tres slots da conta, com o que a tela de selecao mostra

        /// <summary>
        /// A VERSAO DO SERVIDOR -- o PRIMEIRO pacote de toda conexao aceita, escrito no mesmo tratador do aceite
        /// (`GameServer.AoPedirConexao`): o bloco do `FioDaVersao` (`uint marca`, `int numero`, `ulong digital`).
        ///
        /// E a metade "o cliente checa a versao do servidor" do aperto de mao: o cliente so manda o
        /// <see cref="C2S.Login"/> depois de conferir isto (`GameClient.AoChegarAVersaoDoServidor`), e quem nunca
        /// o recebe esta falando com um servidor de antes da checagem. O cliente de outra versao nem chega
        /// aqui -- ele e recusado no pedido de conexao, com este mesmo bloco na carga da recusa.
        /// </summary>
        Versao = 97,
        Snapshot = 3,      // estado de quem esta na MESMA zona: servidorMs (uint) + corpos + projeteis (ver EntityState.IdadeMs)
        Correction = 4,    // "voce nao podia estar ai": posicao corrigida
        PeerLeft = 5,
        ZoneChanged = 6,
        Pong = 7,
        Stats = 8,         // a ficha viva: BP, BP expresso, Ki, vida, velocidade
        PeerLook = 9,      // a APARENCIA de alguem da zona -- mandada UMA vez, nao por tick
        Hit = 11,          // um golpe foi resolvido: quem, em quem, e no que deu
        Corpo = 12,        // o estado de CADA membro do meu personagem (so quando muda)
        Chat = 13,         // alguem falou e eu estou no alcance: canal + quem + o que + o id do corpo de onde saiu (0 = nenhum) + a marca (`MarcaDeFalaAutomatica`)
        Atributos = 14,    // a ficha LENTA: os 8 atributos e o que o menu abre com P mostra
        Skills = 15,       // o que eu aprendi, quantos marcos tenho, e o ESTADO das minhas arvores (ver PorEstadoDeSkills)
        Forma = 16,        // fulano mudou de forma: de, pra, e o byte de `Core.Forms.DegrauDeCena`
        Cargos = 17,       // a lista de cargos: chave, quem ocupa, e o que falta PRA MIM
        Vizinhanca = 18,   // os planetas por perto no espaco (so quando a CHUNK muda)
        Efeito = 19,       // caiu um efeito em mim: id + por quantos ms (0 = passou)
        Construcoes = 20,  // as construcoes de pe na minha zona
        Tech = 21,         // meu nivel de tecnologia, meu zeni e o catalogo com o motivo de cada nao
        Estilos = 22,      // meu estilo ativo, os que aprendi e a maestria de cada um
        /// <summary>
        /// FULANO SALTOU: id + DE ONDE ele saiu + um bool "deixa miragem?".
        ///
        /// SAO DUAS CAMADAS NO MESMO ANUNCIO, e elas tem donos diferentes:
        ///   * o BORRAO do deslocamento sai SEMPRE -- ele nao e tecnica, e so o corpo ter passado ali;
        ///   * a MIRAGEM (o vulto parado) so quando o bool vem ligado, porque ela e a Afterimage.
        ///
        /// O bool custa UM byte (13 -> 14) e existe pra que o borrao nao dependa de skill nenhuma --
        /// era essa dependencia que deixava o NPC sem borrao. Ver `GameServer.AnunciarZanzo`.
        /// </summary>
        Zanzo = 23,
        Porta = 24,        // porta abriu ou fechou (ou: a lista inteira, ao entrar na zona)
        /// <summary>
        /// O CENARIO DESTRUIDO, em tres modos (ver <see cref="CenarioCelula"/>, <see cref="CenarioLimpar"/>
        /// e <see cref="CenarioRetrato"/>): uma celula que acabou de cair, a limpeza de um admin, e o
        /// RETRATO do estrago inteiro de uma zona pra quem chega nela.
        ///
        /// ============================ O RETRATO EXISTE PORQUE UM PACOTE POR CELULA ERA UMA ANIMACAO POR CELULA ============================
        /// Quem entrava numa zona recebia o estrago como N pacotes de "caiu agora", e o cliente
        /// tratava cada um como queda ao vivo: poeira, faisca e tremor em TODAS as celulas de uma
        /// vez -- e, se chegassem antes de o mapa novo montar, nas camadas do mapa VELHO. O dono viu:
        /// "o jogo carrega o cenario normal e depois destroi o que deve estar destruido... roda a
        /// animacao de destruicao pra todos os tiles destruidos ao mesmo tempo, e o loading aumenta".
        /// Um pacote so, com a zona dentro, e o cliente sabe que aquilo e ESTADO.
        /// ==========================================================================================================================
        /// </summary>
        Cenario = 25,

        /// <summary>
        /// AS ARVORES QUE REBROTARAM e OS TOCOS das que cairam, na zona em que estou, em cinco modos -- ver
        /// <see cref="LenhaRetrato"/>. O retrato pra quem chega (ao lado do <see cref="Cenario"/>, que traz as
        /// celulas que cairam); depois, so o que muda. A arvore derrubada e cenario caido e vem pelo pacote de
        /// cima; o TOCO que fica no lugar dela e a arvore que VOLTA sao coisas novas por cima do mundo. Ver
        /// `GameServer.Lenha.cs`.
        /// </summary>
        Lenha = 76,

        /// <summary>
        /// AS CONTAS DO SERVIDOR, so pra quem e administrador.
        ///
        /// Existe porque promover alguem exige VER quem existe -- inclusive quem esta offline, que
        /// e o caso normal (o dono promove o amigo que jogou ontem). O alvo marcado por duplo
        /// clique, que serve pros outros verbs de admin, nao alcanca quem nao esta na tela.
        ///
        /// NAO CARREGA SENHA: nem o sal, nem o hash. So o que o painel desenha.
        /// </summary>
        Contas = 26,

        /// <summary>
        /// AS FERIDAS DE UM CORPO: cinco bytes dizendo quanto cada regiao esta marcada.
        ///
        /// ============================ POR QUE UM PACOTE PROPRIO ============================
        /// O <see cref="Corpo"/> ja carrega o estado de cada membro -- mas SO PRO DONO, porque
        /// membro alheio e informacao de combate (saber que o braco do outro esta quebrado vale
        /// uma luta). As feridas sao a parte VISIVEL disso: um corpo ensanguentado se ve de longe,
        /// e todo mundo tem que ver o MESMO corpo.
        ///
        /// Nao entra no snapshot: dano por membro muda quando alguem apanha, nao trinta vezes por
        /// segundo. Vai pelo caminho do <see cref="PeerLook"/> -- quando muda, e de novo pra quem
        /// chega na zona.
        ///
        /// CINCO BYTES, um por regiao (cabeca, torso, abdomen, bracos, pernas), cada um com dois
        /// nibbles: hematoma e sangue. Ver `Core.Combat.MascaraDeFeridas`.
        /// ==================================================================================
        /// </summary>
        Feridas = 27,

        /// <summary>
        /// O ZANZO CLASH: o duelo de velocidade que comeca quando dois lutadores com Imagem
        /// Remanescente se acertam no MESMO instante.
        ///
        /// Um opcode so pros cinco momentos (o `Sub` diz qual): comecou, tecla nova, placar,
        /// baque invisivel, acabou. Sao poucos bytes e acontecem em rajada dentro de quatro
        /// segundos -- cinco opcodes pra isso encheriam o enum sem separar nada.
        /// </summary>
        Clash = 28,

        /// <summary>
        /// A HORA DO MUNDO: UM `double` com os segundos decorridos desde a origem do tempo.
        ///
        /// ============================ POR QUE SO UM NUMERO ============================
        /// Nao vai aqui nem a hora do planeta, nem a fase da lua, nem se e noite. Tudo isso e
        /// FUNCAO PURA deste numero mais a ficha do planeta (`Core.World.Ceu`), e as duas pontas
        /// tem a ficha -- o cliente le o mesmo `planetas.json` que o servidor, e mundo gerado sai
        /// da seed. Mandar o resultado em vez do instante criaria uma segunda fonte pra hora, que
        /// e exatamente o que este pacote veio matar.
        ///
        /// De quebra, com o instante o cliente sabe que horas sao em QUALQUER planeta, nao so no
        /// que ele esta: a carta estelar consegue dizer "em Namek e dia" sem pedir nada.
        /// ==============================================================================
        ///
        /// O CICLO DO DIA ERA LOCAL ATE AQUI. O `Iluminacao` do cliente somava `delta` a partir
        /// de 0,42 a cada `_Ready` -- dois jogadores no mesmo planeta viam horas diferentes e
        /// quem entrava depois nunca alcancava. Enquanto o ceu era enfeite isso passava; com o
        /// Oozaru pendurado na lua cheia, viraria um virando macaco numa lua que o outro nao ve.
        /// </summary>
        Ceu = 29,

        /// <summary>
        /// UM CLIMA FORCADO nesta zona: tipo, ate quando (segundos do mundo), duracao e forca.
        ///
        /// ============================ SO O FORCADO VIAJA ============================
        /// O clima NATURAL nao vem por aqui, e nao precisa: ele e funcao pura da ficha do planeta
        /// mais o tempo do mundo, que o <see cref="Ceu"/> ja sincroniza. As duas pontas chegam a
        /// mesma chuva sem trocar um byte -- mesma jogada do terreno, da lua e do ceu de estrelas.
        ///
        /// O que NAO se deriva e alguem MANDANDO o ceu mudar: um SSJ3 escurecendo o mundo, um
        /// ritual de magia, um verb de admin. Isso e decisao, e decisao precisa ser contada.
        /// ============================================================================
        ///
        /// `tipo = 0` (Limpo) com `ate = 0` quer dizer "esqueca o que eu mandei" -- o ceu volta a
        /// ser o que o tempo disser. Sem esse caso, cancelar um clima forcado seria impossivel de
        /// anunciar e a zona ficaria presa na tempestade ate o prazo vencer.
        /// </summary>
        Clima = 30,

        /// <summary>
        /// UM DECALQUE NO CHAO: tipo + onde + em que direcao. Vai pra ZONA INTEIRA.
        ///
        /// ============================ POR QUE ISTO VEM DO SERVIDOR ============================
        /// A maioria dos decalques o cliente decide sozinho (chao danificado, agua, sangue) -- sao
        /// consequencia de coisas que ele ja ve. O RASTRO DE ARREMESSO nao: ele so existe se o
        /// arremesso todo tiver 8 tiles ou mais (regra do DU, `death.dm:218`), e a distancia TOTAL
        /// e uma coisa que so quem lancou o corpo sabe -- o cliente ve o corpo passar e nao tem como
        /// saber se ele vai parar no proximo tile ou dez adiante.
        ///
        /// E porque e da zona: quem assiste a briga tem que ver o sulco no chao, nao so quem voou.
        /// =====================================================================================
        /// </summary>
        Decalque = 33,

        /// <summary>
        /// O TORNEIO NA TELA: `byte aviso` (1 = convite, 2 = o convite fechou), `byte tipo`
        /// (1 = Terra, 2 = Outro Mundo), `int segundos` (o prazo do convite) e `string titulo`.
        /// A resposta volta por `C2S.Verbo` (`trn_participar` / `trn_recusar`): o servidor e quem
        /// decide se ainda ha vaga e se a inscricao ainda esta aberta. Ver `GameServer.Torneio.cs`.
        /// </summary>
        Torneio = 55,

        /// <summary>
        /// UM GESTO DE UM CORPO, pra zona inteira: `int corpo` e `byte gesto` (<see cref="GestoDoCorpo"/>).
        /// Nasceu pro Kiai (`Ki2.0/Kiai.dm:16,53`): o `flick("Blast", usr)` e o `emit_Sound(...)` sao
        /// coisas que TODO MUNDO em volta ve e ouve, e ate aqui o unico pacote que fazia isso era o
        /// <see cref="Hit"/> -- do soco. A POSE nao viaja aqui: ela vai pelo snapshot (o servidor
        /// segura `Canalizando` + `CanalAtirando` por `GestoAte`), porque um pacote de pose seria
        /// desfeito pelo snapshot seguinte. Aqui vai o que e INSTANTE: o som, e o "recomece do quadro
        /// zero" do desenho.
        /// </summary>
        Gesto = 56,

        /// <summary>
        /// O CHAVEAMENTO NA TELA (<see cref="ChaveNaTela"/>): competidores, rodadas, lutas e vencedores,
        /// a minha chave, quem luta agora e o centro da arena. Vai pra todo mundo na zona do torneio e
        /// pra todo participante, na montagem da chave e a cada mudanca de fase. Pedido do dono
        /// (2026-09-07): o chaveamento na tela, com a minha luta pulsando, e o "Assistir torneio" no
        /// canto pra quem espera ou nao participa. Ver `GameServer.Torneio.cs:MandarChave`.
        /// </summary>
        Chave = 57,

        /// <summary>
        /// OS BLOCOS ERGUIDOS (parede, piso, porta) da zona em que estou, em quatro modos -- ver
        /// <see cref="BlocosRetrato"/>. O retrato pra quem chega; depois, so o que muda.
        /// </summary>
        Blocos = 58,

        /// <summary>
        /// O SALDO DE QUEM CONSTROI BASE, so pra ele: `double zeni`, `double recursos`, `byte moeda` (a
        /// `Jandirus.Core.Economia.Moeda` com que o servidor esta cobrando as pecas dele) e `bool deUmaPeca`.
        /// Sai em resposta ao verbo `obra_moeda` (a troca de moeda, e o cliente ligando o modo de construir) e
        /// -- com `deUmaPeca` -- UMA vez por pedido de erguer (<see cref="C2S.Bloco"/>), tenha a peca subido ou
        /// nao: e o que deixa o cliente descontar do saldo que mostra as pecas que ainda estao a caminho.
        /// Ver `GameServer.CustoDeObra.cs`.
        /// </summary>
        SaldoDeObra = 87,

        /// <summary>
        /// AS ROCHAS DE MINERIO da zona em que estou, em tres modos -- ver <see cref="RochasRetrato"/>. O
        /// retrato pra quem chega; depois, so a que nasce e a que e colhida. So a CELULA viaja: a arte e uma
        /// so e o cliente ja a tem (`Core/Economia/RochaDeMinerio.cs`). Ver `GameServer.Rochas.cs`.
        /// </summary>
        Rochas = 73,

        /// <summary>
        /// O SERVIDOR VIROU O MEU CORPO: `byte olhar` (<see cref="Jandirus.Core.World.Facing"/>). So pro dono --
        /// os outros veem pelo snapshot. Hoje quem vira e o ataque de ki com alguem marcado
        /// (`GameServer.CravarOlhar`): o corpo local desenha a propria direcao e a manda de volta no pacote de
        /// movimento, entao sem este aviso ele se veria de costas pro proprio tiro -- e desviraria o corpo no
        /// servidor no pacote seguinte.
        /// </summary>
        Olhar = 59,

        /// <summary>
        /// QUEM ESTA DENTRO DESTE MAJIN: `byte n` + n x (`int numero`, `string nome`, `bool devorado`). So pro
        /// dono, e a lista INTEIRA a cada mudanca -- cada entrada vira um botao de expelir no menu dele, e o
        /// caminho de volta e a habilidade `expelir:numero`. Ver `GameServer.MandarAbsorvidosDoMajin`.
        /// </summary>
        AbsorvidosDoMajin = 60,

        /// <summary>
        /// OS CAMPOS DE GRAVIDADE LIGADOS NA MINHA ZONA, a lista INTEIRA a cada mudanca: `byte n` + n x
        /// (`short cx`, `short cy` da maquina, `byte alcance`, `ushort k` + k x (`sbyte dx`, `sbyte dy`)). Os
        /// `k` tiles sao os que o campo alcancou escorrendo da maquina sem atravessar parede, e o alcance
        /// e a caixa que os apara -- as duas metades de `CampoDeGravidade.Alcanca`. So desenho: quem decide
        /// quem pesa e o servidor. Ver `GameServer.MandarCampos`.
        /// </summary>
        CamposDeGravidade = 61,

        /// <summary>
        /// COMO ESTA A DRILL AO MEU ALCANCE -- a resposta do verbo `drill_ver` (o painel do menu da tecla E
        /// pergunta ao abrir) e o que volta depois de coletar ou melhorar. So pra quem perguntou. O corpo do
        /// pacote e escrito e lido num lugar so, `Net/FioDaDrill.cs`: id da obra (0 = nenhuma ao alcance),
        /// nivel, estoque, situacao, reserva do planeta, se e minha, o dono e os meus dois saldos. Ver
        /// `GameServer.Drill.cs`.
        /// </summary>
        Drill = 71,

        /// <summary>
        /// OS NOMES DADOS AOS PLANETAS (o batismo): a lista INTEIRA dos batizados, igual pra todo mundo, mais
        /// um cabecalho PESSOAL -- o direito de quem recebe de batizar o chao em que esta.
        ///
        /// `byte direito` (`Batismo.Direito`) + `string descobridor` (o do chao de quem recebe; vazio fora
        /// de mundo gerado) + `ushort n`, e por entrada `string chave` (`ChaveDePlaneta.Texto`) +
        /// `string nome` + `string porQuem`.
        ///
        /// SUBSTITUI, NAO ACRESCENTA, como o `Mortos`: e o que faz "tirar o nome" chegar sem um segundo
        /// opcode. Vai no login, a cada troca de zona (o direito e do CHAO), a cada batismo e quando um
        /// dominio muda de mao. Ver `GameServer.Batismo.cs`.
        /// </summary>
        NomesDePlanetas = 62,

        /// <summary>
        /// (2026-10-23) A TELA DO KAI KAI: os destinos que o Kai Kai de quem recebe alcanca AGORA -- os doze de sempre e os mundos
        /// gerados do livro de batismo, sem os destruidos. Sai pra quem apertou o verbo SEM destino (o botao ou a tecla), e so
        /// depois da porta do salto (o preco dele), como o `input()` do DM; o cliente abre a tela ao receber. Corpo escrito e lido em
        /// `Net/FioDoKaiKai.cs`. Ver `GameServer.KaiKai.cs`.
        /// (2026-12-07, o pedido 312) O corpo comeca pelo VERBO: a mesma tela serve o Kai Kai, o Devil Bringer, o Rasgo Dimensional, o
        /// Atalho Sagrado e o Ir ao Ceu ou ao Inferno (`KaiKai.Telas`), cada um com a lista e as regras dele.
        /// </summary>
        DestinosDoKaiKai = 180,

        /// <summary>
        /// (2026-10-24) AS MINHAS COPIAS DO SPLIT FORM DE PE: `int n` + n x `int id` -- a lista INTEIRA, que substitui a de antes.
        /// Pessoal, e sai a cada copia que nasce ou se desfaz (`GameServer.MandarMinhasCopiasG12`). E o que deixa o clique do cliente
        /// abrir o menu de ordens numa copia (o `Click()` do `/mob/npc/Splitform`, `Split Forms.dm:28-68`): o snapshot diz onde os
        /// corpos estao, e nao de quem sao. Nada de poder no pacote.
        /// </summary>
        MinhasCopias = 181,

        /// <summary>
        /// (2026-10-27) O MINIJOGO DE ESTUDO (o pedido 120): `byte tipo` (`Core.Tech.TipoDeMinijogo`; zero = a janela fecha) + `int indice`
        /// (o numero atomico, a posicao da molecula) + `string expressao` (a conta) + `byte forma` (a frase) + `byte segundos` + `byte
        /// resultado` (no fechar: 1 certo, 2 errado, 3 tempo) + `byte bonus` (os acertos valendo, 0-6). A resposta nunca vai. Ver
        /// `GameServer.Estudo.cs`.
        /// </summary>
        Estudo = 184,

        /// <summary>
        /// (2026-10-27) A LISTA DE QUEM ENFRENTAR NA MENTE (o pedido 124c): `bool abrir` (falso = a tela fecha: a luta comecou) + `ushort n`
        /// + por linha `byte tipo` (`Core.Npc.MenteOponentes.Tipo`) + `string id` (o do pedido) + `string nome` + `string raca` + `string
        /// genero` + `byte foto` (0 = nenhuma, 2 = de corpo jovem, 3 = a folha nova do Freeza; os bits 2 e 3 sao o tamanho, o pedido 482)
        /// [+ a aparencia]. A foto vai pros habitantes, os chefes e os jogadores vistos desde a lista (a cara de
        /// quando foram vistos); o reflexo e o jogador de ficha antiga o cliente ja guarda. Ver `GameServer.MenteLista.cs`.
        /// </summary>
        MenteOponentes = 185,

        /// <summary>
        /// (2026-10-31, o pedido 198) O JORNAL GALACTICO -- a ultima edicao: `bool aviso` (verdadeiro = edicao nova, o aviso no canto
        /// inferior direito; falso = quem pediu pelo `jornal_ler`, a janela abre na hora) + `long dia` + `string data` + `byte n` e n x
        /// (`byte tipo` (ver `GameServer.TipoDeNoticia`) + `string texto`). O texto vem em portugues, e a tela o traduz. Ver
        /// `GameServer.JornalGalactico.cs` e `Client/JornalGalactico.cs`.
        /// </summary>
        Jornal = 186,

        /// <summary>
        /// (2026-10-31, o pedido 198i) A MISSAO DA PATRULHA de um membro: `bool membro` + (membro) `bool temMissao` + (missao) `string texto` +
        /// `bool naCarta` + (na carta) `int sx`, `int sy`, `byte orbita`, `ulong semente` -- o endereco do planeta da missao, como o da casa
        /// do Bills. Pessoal, e so quando muda. Ver `GameServer.CargoDaPatrulha.cs` e `Client/GameClient.Patrulha.cs`.
        /// </summary>
        MissaoDaPatrulha = 187,

        /// <summary>
        /// (2026-10-31) O NOME DE QUEM JOGA MUDOU NO SERVIDOR: `string nome` (ate <see cref="MaxNomeNoFio"/>), so pro proprio jogador. O
        /// cliente grava o nome do personagem uma vez, no `JoinAccepted`, e o painel do canto o lia ate relogar -- o bio-androide recem-nascido
        /// (o parto troca a persona: "Bio-Androide de ..." ou o nome escrito ao gestar, o pedido 204) aparecia com o nome do criador. So o
        /// RENOME de verdade manda isto: o disfarce e a posse do Neo Tuffle mudam o que o MUNDO ve (`PeerLook`), e o painel mostra quem voce e.
        /// Ver `GameServer.MandarMeuNome` e `GameClient.MeuNomeMudou`.
        /// </summary>
        MeuNome = 188,

        // (2026-12-20, o pedido 467) So para o dono que pediu a paleta de um laboratorio. Id da obra e paleta Bio448.
        CoresLab467 = 197,

        /// <summary>
        /// (2026-11-01, o pedido 213) OS CUSTOS DO OUTRO MUNDO DESTE SERVIDOR: `double volta` + `double multiplicador do Hakai` + `double passe`
        /// + `int dias`. No login e quando um admin os muda (`admin_custos_alem`), pra todo jogador: os botoes da mesa do Enma e o cartao da
        /// aba Admin os escrevem. Ver `Core/World/CustosDoAlem.cs` e `GameServer.CustosDoAlem.cs`.
        /// </summary>
        CustosDoAlem = 189,

        /// <summary>
        /// (2026-12-07, o pedido 312) A JANELA DE ESCOLHA DE UMA SKILL: o que o aperto nu mandava DIGITAR no chat vira uma lista de
        /// botoes (o dono: "Telepathy e outras skills como na imagem n estao funcionando como deveriam"). So pra quem apertou; o clique
        /// volta pelo `C2S.Habilidade`. Corpo escrito e lido em `Net/FioDaEscolha.cs`. Ver `GameServer.EscolhaDeTecnica.cs`.
        /// </summary>
        EscolhaDaTecnica = 190,

        /// <summary>
        /// (2026-12-12, o pedido 367) VOCE SAIU DO COMBATE: voce matou quem estava em combate com voce, e o servidor tirou a sua tag. Sem
        /// corpo; so pra quem matou, pelo canal e a entrega do `S2C.Hit` cheio (`ChannelReliable` + `ReliableOrdered`) e no tique SEGUINTE
        /// ao abate -- e isso que o faz chegar depois do golpe fatal, que rearma o espelho do cliente. O cliente zera o espelho da tag
        /// (`World._lutaAte`) e para a musica de luta. Ver `GameServer.SairDoCombateAoMatar` (`GameServer.Convivio.cs`).
        /// </summary>
        FimDoCombate = 191,

        /// <summary>
        /// (2026-12-14, o pedido 377) As quests deste jogador. Um byte de contagem, depois origem, titulo, rodape e tarefas
        /// (um byte de contagem e pares de texto e bool). Zero apaga o painel. Ver FioDasQuests.
        /// </summary>
        Quests = 192,

        /// <summary>(2026-12-16, o pedido 403) Int do corpo, bool cancelada. A aparencia definitiva vem no PeerLook.</summary>
        CenaDoDemon = 193,
        Mundo412 = 194,
        Vestes412 = 195,

        /// <summary>(2026-12-19, o pedido 452) So ao procurado. Nivel (0 limpa) e, se houver, centro galactico da busca.</summary>
        BuscaDaPatrulha = 196,

        /// <summary>
        /// O QUE DA PRA LEVAR DE QUEM ESTA NOCAUTEADO AO MEU ALCANCE -- a resposta do verbo `saquear` (item 9b do
        /// playtest de 2026-10-10; a regra esta em `Core/Items/Saque.cs`). So pra quem perguntou: id do caido
        /// (int), nome dele (string) e a lista (byte n; n x (id do item, ushort quantidade)). Vazia quer dizer
        /// "nada que de pra levar" -- e ela vai assim mesmo, pra a tela dizer isso em vez de nao abrir.
        ///
        /// (2026-10-13) NO FIM VAO A CARTEIRA DELE -- `double zeni` + `double recursos`, o que da pra roubar de cada um
        /// (zero = nada) -- e quem desenha deixou de ser o menu da tecla E: e a tela da mochila, aberta na mochila do
        /// caido (`TelaDeInventario.AbrirSaque`). O id ZERO, sem lista, manda FECHAR: nao ha mais caido ao alcance.
        /// </summary>
        Saque = 63,

        /// <summary>
        /// O QUE ESTA LARGADO NO CHAO DESTA ZONA -- itens, zeni e recursos (dono, 2026-10-13; a regra esta em
        /// `Core/Items/Chao.cs`). A lista INTEIRA da zona, pra todo mundo que esta nela, toda vez que ela muda, e pra
        /// quem chega (mesmo vazia: e ela que apaga o chao da zona anterior). `ushort n`, e n x (int id, byte tipo
        /// -- `TipoDeLargado` --, string id do item (vazio pra zeni e recursos), double quantidade, float x, float y).
        /// E o mesmo desenho do <see cref="Esferas"/>, que sao a outra coisa que se pega do chao.
        /// </summary>
        Chao = 66,

        /// <summary>
        /// OS PEDIDOS QUE ESPERAM A MINHA RESPOSTA -- o convite de mestre, a licao oferecida, a fusao, o potencial...
        /// (dono, 2026-10-13: *"deveriam aparecer na tela da pessoa como uma notificaçao (assim como tem de torneio)"*;
        /// a tabela esta em `Core/Verbos/PedidosPendentes.cs`). So pro dono, a lista INTEIRA, toda vez que ela muda:
        /// `byte n`, e n x (uint o fato do pedido -- `Verbos.Fatos` --, string o texto, ushort segundos que faltam;
        /// zero = sem prazo). Vazia apaga os cartoes. Quem responde sao os verbs de sempre: o pacote so MOSTRA.
        /// </summary>
        Pedidos = 69,

        /// <summary>
        /// A MINHA CARTEIRA: `double zeni` + `double recursos` (a materia-prima que paga obra ao dobro do preco,
        /// `Core/Economia/Recursos.cs`). So pro dono, e toda vez que um dos dois muda pelo funil da economia
        /// (`GameServer.Recursos.cs`: minerar, cobrar, receber) -- e junto de cada <see cref="Tech"/>.
        ///
        /// POR QUE NAO VAI SO NO <see cref="Tech"/>: aquele pacote e o catalogo inteiro (cem ofertas com nome e
        /// arte), e quem minera muda o saldo a cada segundo. Com a carteira a parte, a aba refaz a pergunta "cabe
        /// no bolso?" de cada oferta (`CatalogoDeObras.ComSaldo`) sem o catalogo viajar de novo.
        /// </summary>
        Carteira = 67,

        /// <summary>
        /// A MINHA MINERACAO: `bool ativa` + `byte ferramenta` (`Core.Economia.Ferramenta`) + `float porSegundo`
        /// (o que o ultimo segundo rendeu) + `float reserva` (a do planeta, de 0 a 1). So pro dono: uma vez por
        /// segundo enquanto ele minera, e uma vez quando ela acaba ou e recusada -- `ativa` falso e o que faz o
        /// corpo local largar a pose (o servidor para a mineracao sozinho quando o chao seca ou o corpo apanha).
        /// </summary>
        Mineracao = 68,

        /// <summary>
        /// CAIU UM RAIO, e ele caiu NUM LUGAR: posicao no mundo + a semente do desenho.
        ///
        /// ============================ POR QUE O RAIO E DO SERVIDOR ============================
        /// Ele era sorteado no cliente, e por isso era um efeito de tela: cada jogador via os
        /// proprios raios, em instantes diferentes, em lugares diferentes. Dois amigos lado a lado
        /// numa tempestade nao viam a MESMA tempestade -- e num jogo em rede isso e a diferenca
        /// entre um clima e um protetor de tela.
        ///
        /// Com a posicao vinda de fora, o raio vira acontecimento do MUNDO: quem esta com a camera
        /// naquele pedaco ve o risco cair; quem nao esta ve o clarao e ouve o trovao, e o trovao
        /// chega atrasado conforme a distancia. E o que da tamanho a tempestade -- saber que
        /// aquilo caiu longe, e onde.
        /// ======================================================================================
        ///
        /// A SEMENTE VIAJA JUNTO pra que o risco tenha a MESMA forma nas duas telas. Sem ela cada
        /// cliente desenharia um zigue-zague diferente pro mesmo raio, e quem estivesse do lado
        /// veria outro relampago.
        /// </summary>
        Raio = 31,

        /// <summary>
        /// O QUE EU CARREGO. So pro dono -- inventario alheio nao e do snapshot, e ver o que o
        /// outro tem na mochila e informacao que o jogo nao da de graca.
        ///
        /// A LISTA INTEIRA, e nao um delta. Sao no maximo 30 pares de (id, quantidade) e ela muda
        /// quando alguem colhe ou come -- nao vale um sistema de diferencas, que tem o modo de
        /// falha de dessincronizar em silencio e so aparecer como "sumiu um item".
        /// </summary>
        Inventario = 32,

        /// <summary>
        /// FULANO VIROU (OU DEIXOU DE SER) OOZARU: id, o byte de <c>Core.Forms.FormaOozaru</c>
        /// (0 nao, 1 regular, 2 dourado), se foi a PRIMEIRA vez daquele macaco, e o byte de
        /// <c>Core.Forms.DegrauDeCena</c>.
        ///
        /// Vai pra ZONA INTEIRA, como o <see cref="Forma"/>: ver alguem virar um macaco de dez
        /// metros e informacao que o mundo tem que ter, nao ficha pessoal.
        ///
        /// ============================ O DEGRAU, NUM PACOTE QUE E SEMPRE CENA CHEIA ============================
        /// A linha do macaco ignora maestria (`Cinematicas.Degrau`), entao o degrau aqui e sempre
        /// `Estreia`... enquanto o pacote for um ACONTECIMENTO. Ele tambem sai como ESTADO, unicast, pra
        /// quem acaba de entrar na zona (`GameServer.SincronizarFormas`) -- e ali vale `Nenhuma`, senao o
        /// recem-chegado ficaria preso assistindo a transformacao de alguem que virou macaco antes de ele
        /// pisar no planeta. Ver `World.AoVirarOozaru`.
        ///
        /// O `primeira` FICA AO LADO DELE porque diz outra coisa: e o carimbo `** Nome **` no chat do
        /// dono. A cena do macaco toca toda vez; o texto, so na estreia.
        /// ==================================================================================================
        ///
        /// ============================ POR QUE NAO E O `S2C.Forma` ============================
        /// A tentacao e obvia -- o Oozaru ate tem entrada no <c>Catalogo</c> (`oozaru`, ordem 10;
        /// `oozaru_dourado`, ordem 20) e o pacote de forma ja carrega (quem, de, pra, primeira).
        /// So que quem recebe `S2C.Forma` acaba em `Cinematicas.Para(def)`, e o macaco precisa de
        /// uma regra propria la dentro pra nao pegar a cena errada. (Ate a leva das 24 cenas novas
        /// aquela funcao tinha FALLBACK POR ORDEM e nunca devolvia null -- ordem 10 caia em `Ssj1`
        /// e ordem 20 em `Ssj2`, e o macaco gigante assistiria, paradinho, a cinematica de Super
        /// Saiyajin. Hoje o fallback nao existe mais, mas a regra da LINHA continua sendo o que
        /// mantem as duas entradas do Oozaru na cena do Oozaru.)
        ///
        /// E o Oozaru e um estado PARALELO no Core (ver o cabecalho de `Core/Forms/Oozaru.cs`:
        /// ele CONVIVE com o SSJ, o multiplicador sai de outro campo, e nao se sobe pra ele).
        /// Empurrar dois estados paralelos por um canal que so guarda um sempre acaba com um
        /// deles apagando o outro.
        ///
        /// O que se perdeu ao divergir: mais um opcode e mais um evento no cliente. O que se
        /// ganhou: a cena do Oozaru fica livre pra ser a que o dono pediu (aura base + tremor de
        /// camera, e NAO a `AuraBigCombined`), sem tocar em nada da escada SSJ.
        /// ===================================================================================
        /// </summary>
        Oozaru = 34,

        /// <summary>
        /// QUEM EU CONHECO -- a lista inteira, pessoal, so quando ela MUDA (ou quando eu peco).
        ///
        /// ============================ POR QUE A LISTA INTEIRA, E NAO O DELTA ============================
        /// Ela e pequena (as pessoas com quem alguem realmente convive, com nome e ficha curta) e
        /// muda devagar -- um ponto de convivio a cada 30 s, e so quando ha alguem por perto. Um
        /// protocolo de delta aqui teria mais estado pra sincronizar do que dados pra mandar, e o
        /// primeiro relog fora de sincronia deixaria a aba mentindo sem ninguem notar.
        ///
        /// PESSOAL, sempre: quem voce conhece e a familiaridade que voce tem com cada um sao SEUS.
        /// Este e o unico pacote da rede que carrega assinatura de personagem -- e ela e OPACA (um
        /// numero de 10 digitos, como no DM), porque a tela a MOSTRA pra quem voce nao conhece.
        /// Ver `ServerPlayer.Assinatura` e `GameServer.MandarConhecidos`.
        /// ==============================================================================================
        /// </summary>
        Conhecidos = 35,

        /// <summary>
        /// OS DETALHES DE UM CONHECIDO (idade, genero, cargo, a historia que ele escreveu, desde quando eu o
        /// conheco): a resposta ao verb `detalhes`, pessoal, UMA pessoa por pacote -- e so pra quem ja
        /// conviveu o bastante com ela (`Convivio.ConvivioParaDetalhes`). Abaixo disso o servidor nao manda
        /// nada. A lista de cima NAO carrega isto de proposito: ela vai inteira a cada mudanca, e mandar a
        /// historia de todo mundo junto seria mandar a quem nao pode ler. O corpo do pacote (e a lista
        /// fechada do que e publico) mora em `FioDosConhecidos`; a regra, em `GameServer.VerboDetalhes`.
        /// </summary>
        DetalhesDeConhecido = 80,

        /// <summary>
        /// **MESTRE E ALUNOS**: o painel de UM jogador -- o mestre dele com o que lhe ensinou (e os colegas que
        /// receberam o mesmo) e os alunos que ele guia, cada um com o progresso no que ELE ensinou. E a resposta
        /// ao verb `alunos`, pessoal, e so pra quem TEM o vinculo; com a tela aberta sai de novo so quando o
        /// conteudo muda. Nao carrega poder de ninguem (`GameServer.Sigilo.cs`). O corpo do pacote (e a lista
        /// fechada do que viaja) mora em `FioDosAlunos`; quem ve o que, em `Core.Skills.ProgressoDeAluno`.
        /// </summary>
        MestreEAlunos = 99,

        /// <summary>
        /// (2026-10-21) **A ABA ALLIES**: os aliados deste personagem (os habitantes recrutados pela amizade -- nivel, poder ESCRITO pela
        /// regra do BP, relacao, ordens) e as amizades em andamento (o medidor de cada habitante). Pessoal, e so quando o que a aba desenha
        /// muda (no maximo 1 Hz, e na hora de cada gesto); a primeira de cada sessao sai sempre, vazia que seja -- vazia, a aba nao existe.
        /// O corpo mora em `FioDosAliados`; a regra, em `Core/Npc/Amizade.cs` e `GameServer.Aliados.cs`.
        /// </summary>
        Aliados = 152,

        /// <summary>
        /// A CASA DO BILLS (dono, 2026-10-11; ver `Core.Npc.BillsEWhis` e `GameServer.Bills.cs`): `bool revelada`
        /// e, so quando revelada, `int sx` + `int sy` (a celula do sistema) + `byte orbita` + `ulong semente do
        /// mundo`. Pessoal, e so sai quando a resposta muda pra aquele jogador (no login, quando o Bills cai na
        /// Terra, e se a casa mudar de lugar). E o que faz a carta estelar marcar o planeta pra quem nao estava
        /// la. Antes da revelacao o pacote NAO leva endereco nenhum; e ele nunca leva numero de poder.
        /// </summary>
        CasaDeBills = 105,

        /// <summary>
        /// QUAL DOS DOIS (Bills, Whis) ESTA AO ALCANCE DA MINHA TECLA E: `int corpo` (0 = nenhum) + `string tipo`
        /// (a chave do menu em `Core.Tech.Interacoes.De`) + `string nome`. Pessoal e por MUDANCA, pelo mesmo
        /// motivo do <see cref="Cadaver"/>: o snapshot diz onde os corpos estao, e nao qual deles tem menu -- e
        /// o menu de quem esta treinando (a saida) nao e o de quem chega (o convite).
        /// </summary>
        DivinoPerto = 106,

        /// <summary>
        /// A FURIA DE ALGUEM IRROMPEU: um id, e mais nada.
        ///
        /// ============================ UM PACOTE VAZIO, E ELE E VAZIO DE PROPOSITO ============================
        /// Nao vai grau, nao vai prazo, nao vai duracao de cena. O grau (`NivelDeRaiva`) e coisa do
        /// SERVIDOR -- e ele que le o gate das formas --, e a cena so existe pra UM deles (a furia
        /// EXTREMA, `Do_Anger_Stuff(1)`); mandar o grau daria ao cliente um numero que ele nao tem o
        /// que fazer com, e o primeiro a "usar" seria alguem escrevendo regra de jogo na tela.
        ///
        /// O prazo tambem nao: a cena mede 5,0 s no Core (`Cinematicas.Furia`) e as duas pontas leem o
        /// mesmo arquivo. Mandar a duracao criaria uma segunda verdade sobre o relogio dela.
        ///
        /// ============================ PRA QUEM ESTA VENDO, E NAO SO PRO DONO ============================
        /// No DM a cena e do MUNDO em volta dele: as ondas de choque sao objetos no chao, o `to_chat` vai
        /// pra `view(src)` e o `emit_RageMusic` toca pra todo `mob` do `view`. Ver alguem explodir de raiva
        /// e informacao que quem esta em volta tem que ter -- e o mesmo argumento que ja tirou o Oozaru
        /// do caminho pessoal.
        ///
        /// O ALCANCE E O DA VISTA DO ENFURECIDO (`GameServer.QuemVeAFuria`), e nao a zona inteira como o
        /// <see cref="Forma"/>: ate 2026-10-11 era a zona, e num planeta o tema de quatro minutos tocava
        /// pra quem estava do outro lado do mapa.
        ///
        /// ============================ E POR QUE NAO E O <see cref="Efeito"/> ============================
        /// A tentacao era obvia: aquele pacote ja carrega "caiu um efeito em mim: id + por quantos ms".
        /// So que ele e PESSOAL (um buff no meu corpo, com prazo) e a furia e um ACONTECIMENTO da zona,
        /// sem estado a sincronizar -- quem chega depois nao deve assistir a uma erupcao que aconteceu
        /// antes de ele pisar ali. Empurrar um acontecimento por um canal de estado e o que fez o
        /// Oozaru precisar de opcode proprio, e pelo mesmo motivo.
        /// =====================================================================================================
        /// </summary>
        Furia = 36,

        /// <summary>
        /// UM ATAQUE DE KI NASCEU OU MORREU: o ACONTECIMENTO, nao o estado.
        ///
        /// ============================ POR QUE DOIS CANAIS PRO MESMO TIRO ============================
        /// A POSICAO do projetil viaja no <see cref="Snapshot"/>, num segundo bloco depois dos corpos
        /// (ver <see cref="ProjetilState"/>) -- e o lugar certo: e estado continuo, 30 Hz, sequenced,
        /// um buffer por zona, e um pacote perdido custa um quadro de posicao velha e nada mais.
        ///
        /// Mas NASCER e MORRER nao sao estado: sao os dois instantes em que ha efeito pra tocar (o
        /// fogo saindo da mao, o estouro na cara de quem levou) e a unica hora em que o tipo, a cor e
        /// o dono precisam ser ditos. Perder isso num canal sem garantia deixa o projetil aparecer do
        /// nada no meio do caminho e sumir sem estourar -- e o cliente nao teria como saber que
        /// perdeu. Entao os dois eventos vao no canal confiavel, e so eles.
        ///
        /// E A MESMA DIVISAO DO <see cref="Zanzo"/>/<see cref="Clash"/>: evento confiavel, estado
        /// barato. O `Sub` diz qual dos dois -- ver <see cref="ProjetilSub"/>.
        /// ===========================================================================================
        /// </summary>
        Projetil = 37,

        /// <summary>
        /// AS TECNICAS DE KI QUE EU INVENTEI, e a MESA aberta (se houver).
        ///
        /// ============================ UM PACOTE SO PRA AS DUAS COISAS ============================
        /// A tela de montagem precisa das duas ao mesmo tempo -- a lista (pra escolher qual editar,
        /// e pra saber quantos slots restam) e o rascunho em edicao com os pontos ja gastos. Manda-las
        /// em dois pacotes deixaria um quadro em que a tela mostra a mesa nova ao lado da contagem
        /// velha, e o numero de pontos e justamente o que o jogador esta olhando quando clica.
        ///
        /// E ELE E A UNICA FONTE DOS PONTOS. O cliente NAO recalcula custo nenhum: aperta o botao,
        /// o servidor aplica a regra do `Core` e devolve a mesa inteira. Uma segunda copia da tabela
        /// de precos no cliente e a regra 4 da casa sendo violada -- e a tabela tem dezoito linhas.
        /// ====================================================================================
        /// </summary>
        Customizadas = 38,

        /// <summary>
        /// OS PLANETAS MORTOS -- a lista inteira, sempre que ela muda (e no login).
        ///
        /// ============================ POR QUE ELE PRECISA EXISTIR ============================
        /// O cliente **enumera planetas sozinho**: a carta estelar chama `Espaco.PreFeitos()` e
        /// `Sistemas.Do` direto, e desenha o que esta a anos-luz da vizinhanca ativa. Um bit no
        /// <see cref="Vizinhanca"/> (que so fala dos planetas por perto) nao alcancaria a carta --
        /// ela poria "Viajar" em cima de um planeta que ja virou po.
        ///
        /// **LISTA INTEIRA, e nao delta.** Ela e pequena por construcao (so entra o que alguem
        /// matou: duas ou tres entradas num servidor com as sagas consumadas), e um delta exigiria
        /// que as duas pontas concordassem sobre o que ja foi mandado -- estado a mais, pra
        /// economizar bytes que nao existem.
        ///
        /// Formato: `byte n`, e por entrada `string chave` + `string nome` + `byte fase` +
        /// `byte estagio` + `double faltam`. A CHAVE e a identidade (nome de pre-feito, ou "#seed" de
        /// procedural) -- ver `Core.World.ChaveDePlaneta`, e por que o nome sozinho nao serve.
        ///
        /// ============================ O `faltam` E O QUE DESENHA A AGONIA ============================
        /// Sao os segundos que restam do passo atual. Sem ele o cliente sabia que um planeta esta
        /// explodindo e nao sabia HA QUANTO TEMPO -- e a crosta de magma, as rachaduras e a explosao
        /// final que o dono pediu sao todas funcao desse numero. Ele nao dava pra integrar do lado de
        /// la: este pacote so sai quando algo MUDA DE ESTAGIO, e os cinco minutos da explosao sao um
        /// estagio so. Ver `GameServer.MandarMortos`.
        /// ================================================================================
        /// </summary>
        Mortos = 39,

        /// <summary>
        /// (2026-10-21) OS PLANETAS COM CHEFE DE SAGA NO MUNDO -- a lista inteira, no login e sempre que ela muda, pra todo jogador:
        /// `byte n` + n x `string chave` (`Core.World.ChaveDePlaneta.Texto`). Irmao do <see cref="Mortos"/>: com os dois o cliente sabe
        /// sozinho se o chao em que ele pisa (ou o planeta da sub-zona dele) esta em perigo, e toca a trilha de combate -- o dono:
        /// *"enquanto vc estiver em um planeta q esta explodindo, a trilha sonora do jogo vai ser a mesma q toca ao entrar em combate, o
        /// mesmo vale quando vc ta em um planeta q ta com boss de saga ativo"*. Ver `GameServer.SubZonas.cs` e `World.SubZonas.cs`.
        /// </summary>
        ChefesNosPlanetas = 161,

        /// <summary>
        /// ONDE ESTA A MINHA NAVE, na coordenada da GALAXIA -- o "Observar" da ponte da Capital Ship.
        ///
        /// ============================ POR QUE UM PACOTE, E NAO UMA LINHA DE CHAT ============================
        /// O texto o `Chat` ja daria. O que ele nao da e a CARTA ESTELAR se centrar na nave: dentro de
        /// uma sala de 100x100 sem janela, `MapaEstelar.MinhaPosicaoNaGalaxia()` nao tem o que
        /// responder -- a zona do interior nao fica em lugar nenhum do universo, e o jogador ficaria
        /// olhando pra o ultimo lugar de onde ele desceu, que pode ser outra galaxia.
        ///
        /// No DM isso era `client.eye = ship`, uma camera. Este port nao tem olho remoto (o corte de
        /// interesse e por ZONA), e a carta estelar responde melhor a mesma pergunta -- ver
        /// `GameServer.NaveGrande.ObservarDaPonte`.
        ///
        /// Formato: `float x` + `float y` + `string zona` + `float cascoPct`.
        ///
        /// NAO HA PACOTE DE "APAGAR", e nao deve haver: quem apaga a marcacao e o proprio cliente,
        /// quando a zona dele deixa de ser o interior de uma nave (ver `World.OnZoneChanged`). Ele
        /// sabe disso sozinho e sabe na hora; um segundo caminho pelo servidor seria uma verdade
        /// duplicada que um dia chega atrasada -- e o sintoma seria a carta apontando pra um casco
        /// que ficou pra tras.
        /// ================================================================================================
        /// </summary>
        Nave = 40,

        /// <summary>
        /// A PREVIA DA LIMPEZA TOTAL DO SERVIDOR -- o primeiro dos dois passos do verb que apaga tudo.
        ///
        /// ============================ POR QUE A PREVIA E UM PACOTE, E NAO LINHAS DE CHAT ============================
        /// O que este pacote carrega nao e informacao: e o SEGUNDO PASSO da confirmacao. Ele traz um
        /// codigo sorteado na hora, que so existe no servidor e so vale por um minuto -- e sem ele o
        /// verb que apaga o mundo nao roda. Isso torna impossivel: apagar o servidor com um clique,
        /// apagar por um botao que o mouse encostou, e apagar com um comando decorado de antes
        /// (o codigo de ontem nao vale hoje).
        ///
        /// Pelo chat isso seria fragil de um jeito bobo: a linha rola pra cima com qualquer conversa,
        /// e o admin confirmaria de memoria -- ou pior, copiaria do log um codigo velho. Num pacote, o
        /// painel desenha a lista, o codigo e o campo de digitacao no mesmo lugar, e o codigo morre
        /// junto com a tela.
        ///
        /// AS LINHAS SAO O INVENTARIO: uma por sistema do mundo, com a CONTAGEM ("858 conta(s)",
        /// "12 construcao(oes) de pe"). Quem confirma tem que saber o tamanho do que esta fazendo --
        /// e o tamanho e um numero, nao um adjetivo.
        /// ========================================================================================================
        ///
        /// Formato: `string codigo` + `ushort segundosDeValidade` + `byte n` + n x `string linha`.
        /// Codigo vazio quer dizer "a previa venceu ou foi consumida" -- e o que fecha o painel.
        /// </summary>
        Limpeza = 41,

        /// <summary>
        /// QUAL NAVE ESTA EMBAIXO DE MIM -- o alvo da tecla E quando nao ha nada no chao pra apertar.
        ///
        /// ============================ POR QUE O SNAPSHOT NAO RESPONDE ISTO ============================
        /// Ele quase responde: <see cref="EntityState.Pilotando"/> diz que ha uma nave, e
        /// <see cref="EntityState.NaveGrande"/> diz se ela e a grande. Dois bits, e eles bastavam pra
        /// escolher o SPRITE, que era pra que nasceram. Nao bastam pra montar um MENU: o menu do pod
        /// oferece "Melhorar velocidade" e o do foguete oferece "Recondicionar", e os dois bits nao
        /// distinguem pod de foguete. E nao ha um terceiro bit: o segundo byte de flags fechou com o
        /// `BitNaveGrande` (ver o comentario de la).
        ///
        /// ALARGAR O SNAPSHOT SERIA O CANAL ERRADO de qualquer jeito. Ele sai 30 vezes por segundo
        /// POR CORPO, e "em que veiculo eu estou" muda uma vez por embarque e so interessa a UMA
        /// pessoa -- a que embarcou. E o mesmo argumento que o proprio `BitNaveGrande` escreveu pra
        /// nao mandar o caminho da arte, invertido: aquilo todo mundo precisa ver, isto nao.
        ///
        /// Entao ele e pessoal e por evento, igual ao <see cref="Nave"/> logo acima: sai no embarque,
        /// no desembarque, ao assumir e ao largar o leme, e quando a nave deixa de existir.
        /// ==========================================================================================
        ///
        /// Formato: `string tipo` + `string nome`. O tipo e o id do catalogo ("Spacepod",
        /// "Rocket_Ship", "Capital_Ship") e e ele que escolhe as acoes do menu; o nome e o que o
        /// menu ESCREVE, e vem junto porque o veiculo nao esta em lista nenhuma do cliente -- ele
        /// saiu do pacote de construcoes ao ser pilotado.
        ///
        /// **TIPO VAZIO QUER DIZER "NENHUM"**, e por isso este pacote tem o "apagar" que o
        /// <see cref="Nave"/> nao tem: aqui quem desembarca continua na mesma zona (o pod fica aos
        /// seus pes), entao o cliente nao tem como saber sozinho que deixou de estar a bordo.
        /// </summary>
        Veiculo = 42,

        /// <summary>
        /// OS CHEFES QUE EU JA VI, e portanto posso reenfrentar dentro da propria mente.
        ///
        /// ============================ POR QUE O NOME VIAJA JUNTO DO ID ============================
        /// Porque o cliente **nao le o `npcs.json`**. Ele conhece o que pode apertar, e conhece pelo
        /// pacote -- exatamente o argumento que o <see cref="Tech"/> ja escreveu pro catalogo de
        /// obras ("a arte vem do servidor porque o cliente nao le `construcoes.json`") e que o
        /// <see cref="Veiculo"/> repetiu pro nome do veiculo. Mandar so o id faria o menu oferecer
        /// "enfrentar freeza_namek".
        ///
        /// LISTA INTEIRA E NAO INCREMENTO, como os <see cref="Estilos"/> e as
        /// <see cref="Customizadas"/>: ela tem poucas entradas, cresce uma vez por chefe na vida do
        /// personagem e um "acrescente este" exigiria que as duas pontas nunca perdessem um pacote.
        /// Sai no login e a cada chefe novo anotado.
        /// ====================================================================================
        ///
        /// Formato: `byte n` + n x (`string molde`, `string nome`). O molde volta ao servidor no
        /// canal de habilidade como `mente_chefe:&lt;molde&gt;`.
        /// </summary>
        MenteChefes = 43,

        /// <summary>
        /// UM QUADRO DE VOZ DE ALGUEM QUE EU TENHO DIREITO DE OUVIR.
        ///
        /// ============================ ELE SO EXISTE PORQUE O SERVIDOR JA CORTOU ============================
        /// Este pacote **nunca sai** pra quem esta longe, em outra zona, ou pra quem nao cabe nas quatro
        /// vozes mais proximas (<see cref="Core.Social.VozLocal.MaxFalantesPorOuvinte"/>). Nao ha campo
        /// "ignore isto": quem nao devia ouvir nao recebe o byte. Ver o cabecalho de `VozLocal`.
        /// ================================================================================================
        ///
        /// Formato: `int falante` + `ushort seq` + `byte distancia` + `byte parede` + `byte n` + n bytes
        /// de payload Opus. **49 B tipicos**, + 28 B de UDP/IP = 77 B por quadro, 50x por segundo.
        ///
        ///   * `seq` -- numero do quadro NA ORIGEM. O canal e sequenciado e nao confiavel, entao chega
        ///     buraco: e o `seq` que diz ao decodificador que houve perda (o Opus preenche o vao) em
        ///     vez de ele emendar duas metades de silabas diferentes.
        ///   * `distancia` -- 0..255 sobre o alcance da fala. **Nao e redundante com a posicao do corpo**:
        ///     quem voa alto some da TELA de quem esta no chao (`Voo.Enxerga`), e ai o ouvinte tem a
        ///     voz e nao tem o corpo. (Do SNAPSHOT ele nao some: o corte da vista e do cliente, o
        ///     buffer da zona vai igual pra todo mundo.) Ver `VozOuvida.Tocar`.
        ///   * `parede` -- 1 quando ha parede no meio. **Quem responde isso e o servidor**, consultando o
        ///     MESMO bitset que cega a vista (`.vis`). O cliente decide como aquilo SOA; ele nao decide
        ///     se ha parede, senao a voz e a vista discordariam sobre o que e parede.
        /// </summary>
        Voz = 44,

        /// <summary>
        /// UM QUADRO DE VOZ QUE CHEGOU PELO RADIO DO SCOUTER: `int falante` + `ushort seq` + `byte n` + n bytes
        /// de Opus (<see cref="FioDoRadio"/>). Irmao do <see cref="Voz"/>, sem distancia e sem parede -- radio
        /// nao tem perto nem longe -- e, como ele, **so sai pra quem tem direito de ouvir**: scouter ligado, a
        /// mesma frequencia, o mesmo planeta (ou ate 500 tiles, no espaco). Ver `GameServer.Radio.cs`. Quem
        /// recebe toca SO no ouvido esquerdo, com o efeito de radio (`Client/RadioOuvido.cs`).
        /// </summary>
        VozDeRadio = 64,

        /// <summary>
        /// O ESTADO DO MEU RADIO: `ushort frequencia` (<see cref="FioDoRadio"/>). Pessoal; sai no login e a cada
        /// pedido de troca (o verbo `radio_frequencia`), inclusive quando o pedido e recusado.
        /// </summary>
        Radio = 65,

        /// <summary>
        /// ESTE CORPO ESTA MORTO -- e o desenho disso e a AUREOLA sobre a cabeca.
        ///
        /// Formato: `int id` + `bool tem` + (v0.3.2) `bool passagem` -- o morto DE PASSAGEM pela Transmissao, meio transparente na tela
        /// de todos (`ServerPlayer.EmPassagem`, `CharacterVisual.MostrarDePassagem`). Tres campos, seis bytes.
        ///
        /// ============================ POR QUE NAO E UM BIT DO SNAPSHOT ============================
        /// Os dois bytes de flags do <see cref="EntityState"/> estao CHEIOS -- o primeiro com direcao
        /// (2 bits), pose (3) e rabo/oculto/andando; o segundo com os oito de carga, sobrecarga,
        /// deitado, correndo, voando, sem-redeas, pilotando e nave grande. Um terceiro byte custaria
        /// um byte por corpo por tique (com 151 habitantes na zona, ~4,5 KB/s) pra carregar UM bit
        /// que muda **duas vezes por vida de personagem**.
        ///
        /// Entao ela vai pelo canal do estado LENTO, que este port ja tem em duas cores -- o
        /// <see cref="Feridas"/> e o <see cref="Forma"/>: reliable, so quando MUDA, e reenviado a
        /// quem entra na zona. Custo por tique: zero.
        ///
        /// ============================ E A POSE NAO RESPONDE ISTO ============================
        /// A tentacao seguinte era um valor novo no enum <see cref="Pose"/> -- na epoca sobrava o 7.
        /// Nao servia: pose e o que o corpo ESTA FAZENDO, e o morto do Outro Mundo anda, voa e treina
        /// -- a aureola sumiria a cada passo dele. Ver `Core/World/Alem.cs`.
        ///
        /// (O 7 JA FOI GASTO, e foi gasto pela pergunta certa: <see cref="Pose.Canalizando"/>, que E
        /// o que o corpo esta fazendo. Se a aureola tivesse ficado com ele, o raio e que teria virado
        /// um bit espremido em outro lugar -- e o campo teria acabado do mesmo jeito, so que dizendo
        /// a coisa errada.)
        /// ======================================================================================
        /// </summary>
        Aureola = 45,

        /// <summary>
        /// UMA CENA DO BIO-ANDROIDE COMECOU: um id e QUAL cena (um byte, <c>Core.Forms.CenaBio</c>).
        ///
        /// ============================ POR QUE NAO E O <see cref="Forma"/> ============================
        /// Pelo mesmo argumento que ja tirou o <see cref="Oozaru"/> daquele canal, e ele e mais forte
        /// aqui: DUAS das tres cenas nao sao de forma nenhuma. Elas sobem um `bio_stage` -- estado
        /// PERMANENTE de corpo, que no port viaja como troca de APARENCIA (`Appearance.Corpo`, ver
        /// `Core.Races.BioAndroids`) e nao como entrada do catalogo de formas. Nao ha `de`, nao ha
        /// `para` e nao ha `DegrauDeCena` a mandar: elas acontecem uma vez na vida e nao tem versao
        /// encurtada, porque nao ha maestria em evoluir.
        ///
        /// A terceira (o SSJ2 pela morte) E de forma -- e ela sai pelo <see cref="Forma"/> **tambem**,
        /// com `semCena`, porque a forma tem que chegar a zona inteira do jeito normal. Este pacote
        /// carrega so o que aquele nao sabe dizer: que a cinematica que acompanha aquela forma nao e a
        /// do Super Saiyajin 2, e sim a curta do bio (o DM pula a saiyajin: `DNALabs.dm:697`).
        ///
        /// ============================ PRA ZONA INTEIRA, COMO O <see cref="Forma"/> ============================
        /// No DM os `to_chat` vao pra `view(src)`, o tremor e `Quake()` em todo mundo do planeta e os
        /// feixes de chao sao objetos que ANDAM pelo mapa. Ver alguem virar Cell e informacao que quem
        /// esta em volta tem que ter.
        ///
        /// ============================ E O PACOTE NAO CARREGA PRAZO NEM ARTE ============================
        /// Mesma regra da <see cref="Furia"/>: os relogios (28,0 s a evolucao, 8,0 s o SSJ2) e a folha
        /// de silhueta (`bioto2`/`bioto3`) moram no Core, em `Cinematicas`, e as duas pontas leem o
        /// mesmo arquivo. Mandar qualquer um dos dois criaria uma segunda verdade sobre eles.
        /// ==========================================================================================
        /// </summary>
        CenaDoBio = 46,

        /// <summary>
        /// HA UM CADAVER AO ALCANCE DA MINHA MAO -- o alvo virtual da tecla E.
        ///
        /// ============================ ELE E O IRMAO EXATO DO <see cref="Veiculo"/> ============================
        /// E pelo mesmo motivo, ja escrito la: o menu de interacao procura alvo na LISTA DE CONSTRUCOES
        /// da zona, e um cadaver nao e uma construcao -- ele e um CORPO (ver `Core/World/Cadaver.cs`, e
        /// o porque de ele ser corpo e nao objeto como no DM). Sem este pacote, enterrar seria a unica
        /// acao do jogo sem porta, exatamente como o piloto era a unica pessoa sem acesso ao proprio
        /// veiculo antes daquele.
        ///
        /// ============================ POR QUE O SNAPSHOT NAO RESPONDE ISTO ============================
        /// Ele nem chega perto: o snapshot diz onde os corpos estao, e nao **qual deles e um cadaver**.
        /// Um bit novo pagaria por corpo por tique pra zona inteira -- e "ha um corpo a dois tiles de
        /// mim" muda uma vez por aproximacao e interessa a UMA pessoa. Nao ha bit sobrando de qualquer
        /// forma: os dois bytes de flags do <see cref="EntityState"/> fecharam.
        ///
        /// Entao ele e pessoal e por MUDANCA (nao por tique): sai quando o cadaver mais proximo passa a
        /// ser outro, e sai vazio quando deixa de haver um.
        /// ==========================================================================================
        ///
        /// Formato: `int id` + `string nome`. O id volta ao servidor no verbo `enterrar` e e ele que
        /// desempata dois corpos empilhados; o nome ("corpo de Fulano") e o que o menu ESCREVE, e vem
        /// junto porque o cliente nao tem lista de cadaveres nenhuma -- mesmo argumento que fez o nome
        /// do veiculo viajar junto do tipo dele.
        ///
        /// **ID ZERO QUER DIZER "NENHUM"**: e ele que APAGA a dica quando o jogador se afasta.
        /// </summary>
        Cadaver = 47,

        /// <summary>
        /// A CINEMATICA DA FUSAO COMECOU: **dois ids** -- quem convidou e quem aceitou, nessa ordem.
        ///
        /// Formato: `int dono` + `int passageiro`. Oito bytes, uma vez por fusao.
        ///
        /// ============================ ELE E O IRMAO EXATO DO <see cref="CenaDoBio"/> ============================
        /// Mesmo papel, mesma justificativa: o <see cref="Forma"/> nao serve porque **fundir nao e uma
        /// forma** -- nao ha `de`, nao ha `para`, nao ha <c>DegrauDeCena</c> (nao ha maestria em
        /// fundir) e nao ha versao encurtada. E, como la, o pacote **nao carrega prazo nem arte**: o
        /// relogio da cena, o instante da virada (que e o FIM da animacao da luz --
        /// `Cinematicas.SegundosDaLuzDaFusao`) e a folha (`FusionLight.tres`) moram no Core, em
        /// `Cinematicas.Fusao`, e as duas pontas leem o mesmo arquivo.
        ///
        /// ============================ E POR QUE ELE CARREGA DOIS IDS ============================
        /// Porque esta e **a unica cena do jogo com dois corpos em quadro**. O pedido do dono e literal
        /// sobre isso -- *"UM efeito em cima dos dois personagens"* --, e o segundo id e a unica coisa
        /// que o cliente nao teria como deduzir: no instante em que a cena comeca os dois ainda sao
        /// duas pessoas comuns, sem nada no snapshot que os ligue.
        ///
        /// A ORDEM IMPORTA e ela e a do dono do jogo: quem CONVIDOU e quem controla, e e no corpo dele
        /// que a fusao nasce. O cliente roda a cena naquele corpo e usa o segundo para uma coisa so:
        /// achar o **ponto medio** onde a unica luz da fusao fica (ver `Transformacao._alvoIrmao` e
        /// `Transformacao.PontoMedioDaLuz`).
        ///
        /// ============================ PRA ZONA INTEIRA, COMO A <see cref="CenaDoBio"/> ============================
        /// Dois lutadores virando um, com o chao se soltando e o clarao de tela, e informacao de quem
        /// esta em volta -- e no DM o anuncio da fusao ja sai pra `view(9)` (`Fusion.dm:727`).
        /// ============================================================================================
        /// </summary>
        CenaDeFusao = 48,

        /// <summary>
        /// AS ESFERAS DO DRAGAO DESTA ZONA -- as estatuas, as sete no chao, e o dragao quando esta de pe.
        ///
        /// ============================ TRES COISAS NUM PACOTE, PELO ARGUMENTO DAS OBRAS ============================
        /// A <see cref="Construcoes"/> ja leva construcao, nave parada e mobilia de interior no mesmo
        /// pacote, e o cabecalho do `MandarObras` explica: *"nao por economia de opcode, porque pro
        /// cliente uma nave POUSADA e exatamente o que uma construcao e"*. Vale igual aqui -- estatua,
        /// esfera e dragao sao a mesma coisa pro cliente: um sprite ancorado num ponto da zona, no
        /// Y-sort, com um nome. O <see cref="CoisaDeEsfera"/> na frente diz qual e.
        ///
        /// ============================ E A FOLHA VIAJA COMO SIMBOLO, NAO COMO `res://` ============================
        /// Aqui esta a diferenca em relacao a <see cref="Construcoes"/>, e ela e de PROCEDENCIA: la o
        /// caminho vem do `construcoes.json`, que e dado extraido; aqui nao ha catalogo, e cravar
        /// `res://` no servidor seria o servidor conhecendo a arvore de assets do Godot -- exatamente o
        /// que a regra 0.1 da casa proibe. Entao viaja "comum"/"namek"/"estatua"/"shenron"/"porunga", e
        /// quem traduz e o `EsferaDesenhada.FolhaDe` do cliente.
        /// =====================================================================================================
        ///
        /// So quando MUDA -- nunca por tique. Nascer, espalhar, pegar, largar e invocar sao eventos.
        /// </summary>
        Esferas = 49,

        /// <summary>
        /// AS SUPER ESFERAS QUE EU ALCANCO, o meu placar, e o sinal do radar dourado.
        ///
        /// ============================ ELE NAO MANDA O CICLO, E ISSO E O SIGILO ============================
        /// A posicao das sete e funcao pura de (semente do universo, numero, ciclo) e o cliente ja tem a
        /// semente -- ou seja, o unico dado que falta pra montar o mapa do tesouro inteiro e o CICLO, e
        /// ele nao viaja. O que viaja e o que se ve daqui (recorte por CHUNK, o mesmo do resto do
        /// espaco) e uma FRASE de radar que o servidor ja resolveu.
        ///
        /// E o `SaveItem = 0` do original dito de outro jeito: *"o obj so existe enquanto o setor esta
        /// carregado"* (`ProceduralSpace.dm:1503`).
        /// ==========================================================================================
        /// </summary>
        SuperEsferas = 50,

        /// <summary>
        /// **O MENU DO DRAGAO**: a janela de desejos de UM jogador -- as linhas que o dragao atende, o motivo
        /// de cada linha apagada, e as respostas da segunda etapa ("Pra quem?": "Para mim" e a lista de quem o
        /// desejo alcanca). E o `input() in WishList` e o `input() in deadlist` do DM (`WishTable.dm:150` e
        /// `:225`) num pacote so. Ver `Core/Magic/MenuDoDragao.cs`.
        ///
        /// PESSOAL E SO QUANDO MUDA: sai pra quem invocou (com `abrir`), pra quem apertou "Ver os desejos", e
        /// de novo so quando a assinatura do menu dele muda. Com `fechar`, o dragao que ele olhava foi embora.
        ///
        /// O FORMATO MORA NUM LUGAR SO, escrito e lido lado a lado: `Net/FioDoMenuDoDragao.cs`.
        /// </summary>
        MenuDoDragao = 82,

        /// <summary>
        /// O DISCO DO DRAGON RADAR: onde estao as esferas ACORDADAS deste mundo, em relacao a mim -- e so
        /// pra quem tem o radar na mochila. Sem o aparelho nao sai pacote nenhum; perdeu, sai um
        /// "desligado". Pessoal, e so quando o que o disco mostra muda (no maximo 1 Hz). O corpo do pacote
        /// mora em `FioDoRadarDeEsferas`; a regra, em `GameServer.RadarDeEsferas.cs`.
        /// </summary>
        RadarDeEsferas = 91,

        /// <summary>
        /// (2026-10-19) O CARTAO DOS SERVICOS DO OUTRO MUNDO na aba World: o servico em curso (com o andamento e o prazo) e a rede inteira,
        /// com o estado de cada um. Pessoal, e so quando o cartao muda (no maximo 1 Hz). O corpo mora em `FioDoServicoDoAlem`; a regra, em
        /// `Core/World/ServicosDoAlem.cs` e `GameServer.ServicosDoAlem.cs`.
        /// </summary>
        ServicoDoAlem = 130,

        /// <summary>
        /// **O REFUGIO**: o planeta natal desta pessoa foi destruido, e estas sao as saidas.
        ///
        /// ============================ POR QUE UM PACOTE, E NAO CHAT ============================
        /// A conquista inteira responde em texto de proposito (ver `MenuJogo.BlocoDeDominio`), e
        /// isso continua certo la: sao verbos que o servidor responde com uma frase. **Aqui nao**:
        /// o jogador precisa ESCOLHER entre duas coisas que so o servidor conhece -- quais dominios
        /// dele ainda estao de pe (livro de dominios) e quais mundos vivos sobraram perto de casa
        /// (a vizinhanca depende de quais planetas morreram, que e estado de servidor).
        ///
        /// O cliente calcula a vizinhanca sozinho na CRIACAO (`Bercos.IrmasDoNatal`, funcao pura) e
        /// nao consegue calcular esta: la nenhum planeta tinha morrido ainda.
        /// ===================================================================================
        ///
        /// `precisa = false` quer dizer "o seu berco esta de pe" -- e como a tela some quando o
        /// planeta volta (um desejo das Esferas ressuscita mundo). Sem esse caso, a escolha de uma
        /// catastrofe que ja passou ficaria na tela pra sempre.
        ///
        /// `abrir` e o servidor PEDINDO pra tela aparecer agora (a chegada ao Outro Mundo ou o login -- UMA vez so por
        /// catastrofe, desde a v0.3.0). Sem ele, o mesmo pacote e so uma atualizacao de quem ja esta olhando.
        ///
        /// (v0.3.0) NO FIM, A TERRA -- a saida B3, o ponto de encontro: `bool serve` (viva e com mapa) + `bool escolhida` +
        /// `float minutos de voo de onde era casa`. Ver `GameServer.Refugio.TerraServeDeRefugio`.
        /// </summary>
        Refugio = 51,

        /// <summary>
        /// (2026-12-20, o pedido 476) Aba Sense, mesmo de scouter equipado. O bit do antigo Scan vai sempre falso,
        /// seguido pelo nivel da skill, a contagem em um byte e as presencas. So poder relativo, nunca o BP.
        /// </summary>
        Sentidos = 52,

        /// <summary>(2026-12-20, o pedido 476) Visor ligado. Geracao, zona e leituras dos outros corpos. Ver PutVisorScouter.</summary>
        VisorScouter = 198,

        /// <summary>
        /// O PISCAR DO INSTANT TRANSMISSION, pra zona inteira: <c>int corpo</c> + <c>float x</c> + <c>float y</c>.
        /// O mesmo efeito de desviar um golpe, na saida e na chegada. O som e do cliente, posicionado.
        /// Ver <c>GameServer.Transmissao.cs</c>.
        /// </summary>
        TransmissaoPiscar = 164,

        /// <summary>
        /// O NIVEL DO INSTANT TRANSMISSION de quem joga: um <c>byte</c> (0 = nao tem a skill; 1..5 = o alcance).
        /// A aba Sense so desenha o botao nos cartoes cujo alcance cabe neste nivel. Sai junto da lista.
        /// </summary>
        NivelDaTransmissao = 165,

        /// <summary>
        /// OS FATOS DE QUEM JOGA: um `uint` com os bits de `Core.Verbos.Fatos` -- o que so o servidor sabe
        /// e que decide quais VERBS existem pra este personagem (tem coletores? ha um convite de fusao na
        /// mesa? guia um aluno? a bandeira deste planeta e dele?). Raca, livro, mochila e cargos ja
        /// viajavam; isto e o resto, e e o que deixa o menu parar de mostrar a todo mundo um botao que so
        /// um punhado pode usar. Pessoal, e so sai quando muda (5 Hz no maximo). Ver `GameServer.Fatos.cs`.
        /// </summary>
        Fatos = 85,

        /// <summary>
        /// O KI DIVINO DE QUEM JOGA: `byte bits` (<see cref="BitsDoGodKi"/>) + `byte exposicao` (0 a 100, o
        /// medidor do despertar) + `ushort maestria` (a maestria divina em DECIMOS de ponto, 0 a 1000; zero
        /// pra quem nao despertou). Pessoal, e so sai quando muda (1 Hz no maximo). E o que a aba World
        /// desenha no cartao "Ki divino" -- o lugar ser divino ou nao o cliente sabe sozinho, pela seed
        /// (`Core.World.AtmosferaDivina`). Ver `GameServer.GodKi.cs`.
        /// </summary>
        GodKi = 94,

        /// <summary>
        /// O KI DIVINO DESPERTOU NUM CORPO: `int corpo`. Um ACONTECIMENTO, pra quem esta na zona e dentro
        /// da vista: o som do ki divino chegando e um anel de luz em volta dele. Sai uma vez, no instante
        /// do despertar -- quem chega depois nao tem o que ver. Ver `GameServer.GodKi.AnunciarODespertar`.
        /// </summary>
        GodKiDespertou = 95,

        /// <summary>
        /// O PODER EM USO DE QUEM JOGA: `byte porcento` (1 a 100: quanto do PROPRIO poder o corpo esta usando)
        /// + `byte bits` (<see cref="BitsDoPoderEmUso"/>: escondido, por vontade, a espera do sigilo, relaxado).
        /// Pessoal, e so sai quando muda (na hora em que o jogador mexe; 5 Hz no maximo pelo tique). E o que o
        /// HUD e a aba Ki leem pra dizer "usando 40% do poder", "relaxado", "escondendo o poder". Nao leva
        /// numero de poder. O corpo do pacote e o <see cref="PoderEmUsoState"/>; ver `GameServer.PoderEmUso.cs`.
        /// </summary>
        PoderEmUso = 117,

        /// <summary>
        /// AS PECAS DE CORPO NO CHAO DA ZONA -- o RETRATO, pra quem chega: zona (hash) + n +
        /// n x (recorte, X, Y, quanto falta em ms).
        ///
        /// ============================ POR QUE UM RETRATO, ALEM DO `Decalque` ============================
        /// O <see cref="Decalque"/> de `Membro` e o INSTANTE: sai uma vez, pra quem esta na zona quando o
        /// braco cai. Quem entra depois, reloga ou volta do Outro Mundo nunca o recebeu -- e a peca do
        /// BYOND e um objeto que fica no turf por 600 s (`mobparts.dm:397`), visto por quem chegar. E a
        /// mesma familia de defeito que o `Cenario` e as `Obras` ja pagaram, e a mesma cura: o servidor
        /// guarda, e reapresenta na entrada da zona (login e `MoveToZone`, ao lado do `MandarCenario`).
        ///
        /// A LISTA INTEIRA, e nao um delta: no maximo 32 entradas (`PecasNoChao.TetoPorZona`) de 13
        /// bytes, e o cliente acabou de limpar o chao da zona anterior. Vazio tambem sai -- e ele que
        /// diz "aqui nao ha peca nenhuma" a quem guardou o retrato da zona de onde veio.
        ///
        /// LEVA QUANTO FALTA de cada uma, e nao quando caiu: o relogio do cliente nao e o do servidor, e
        /// "faltam 43 s" e a unica frase que as duas pontas entendem igual.
        /// ==============================================================================================
        /// </summary>
        Pecas = 53,

        /// <summary>
        /// (2026-10-26) AS MARCAS DE DESTRUICAO NO CHAO DA ZONA -- crateras e trilhas (<see cref="MarcaDeDestruicao"/>) --, o RETRATO pra
        /// quem chega: zona (hash) + `ushort n` + n x (tipo, X, Y, direcao, quanto falta em ms). O irmao do <see cref="Pecas"/>, pelo mesmo
        /// motivo e com a mesma regra: o <see cref="Decalque"/> e o instante, e uma marca que fica UM DIA DO JOGO no chao tem que chegar
        /// a quem entra depois, reloga ou volta de outro planeta. A lista INTEIRA (no maximo `MarcasNoChao.TetoPorZona`, por isso o
        /// `ushort`), e vazio tambem sai. Sai junto do <see cref="Pecas"/> (`GameServer.MandarPecas`).
        /// </summary>
        Marcas = 182,

        /// <summary>
        /// QUEM ESTA ONLINE, pra um admin escolher o alvo de um verb sem ter marcado ninguem: `ushort n`
        /// + n x (`int id`, `string nome`, `string onde`). E o `input(... in world)` dos verbs de admin
        /// do original, sem travar a tela. So sai pra admin, a pedido (`admin_online`).
        /// </summary>
        Online = 54,

        /// <summary>
        /// (v0.3.0) O MODO DAS RACAS DO SERVIDOR, pro cartao da aba Admin: `byte modo` (`Core.Races.ModoDeRacas`: 0 padrao,
        /// 1 aleatorio). So sai pra admin -- a pedido (`admin_modo_racas` sem argumento) e quando um admin o muda. Ver
        /// `GameServer.ModoDeRacas.cs`.
        /// </summary>
        ModoDeRacas = 118,

        /// <summary>
        /// (v0.3.0) UM CHEFE DE SAGA CHEGOU -- pra TODO jogador do mundo, em qualquer planeta: `int id` + `string nome` +
        /// `string planeta` (o nome bonito) + `string frase` (a da chegada) + `string raca` + `string genero` + a aparencia
        /// inteira (o retrato e o mesmo boneco do mundo). Desenhado pelo `Client/CenaDaChegada.cs`, que nao prende ninguem.
        /// Ver `GameServer.ChefeDeSaga.cs`.
        /// </summary>
        ChegadaDoChefe = 119,

        /// <summary>
        /// (v0.3.0) A CENA DE UM DEGRAU DE CHEFE DE SAGA COMECOU: `int id` + `byte cena` (`Core.Forms.Cinematicas.CenaDeChefe`).
        /// Irmao do <see cref="CenaDoBio"/>: acontecimento de zona, sem prazo nem arte no pacote (a cena mora no Core). Sai ANTES
        /// da aparencia nova, e o corpo novo espera a virada no cliente. Ver `GameServer.ChefeDeSaga.cs`.
        /// </summary>
        CenaDoChefe = 120,

        /// <summary>
        /// (v0.3.2) AS ESCOLHAS DE UMA PERGUNTA DO MENU DA TECLA E -- o `input() in list()` do DM com a lista VIVA, a que so o servidor
        /// sabe montar: `string verbo` + `byte n` + n x `string escolha`. E a resposta a um verbo de `Interacoes.Forma.Lista` mandado
        /// com o argumento vazio; o menu desenha um botao por escolha, e o clique manda o MESMO verbo com ela. A primeira: os mundos do
        /// passe do Enma (o dono, 2026-10-16: *"deveria ser uma lista e nao ter q digitar o nome"*). So pra quem perguntou.
        /// </summary>
        Escolhas = 121,

        /// <summary>
        /// (2026-10-16) UM DEGRAU DA SAGA DO CORRUPTED MAJIN COMECOU: `int id` + `byte cena` (`Core.Forms.Cinematicas.CenaMajin`, o
        /// numero da forma 1 a 4). Irmao do <see cref="CenaDoBio"/> e do <see cref="CenaDoChefe"/>: acontecimento de zona, sem prazo
        /// nem arte no pacote (a cena mora no Core). Sai ANTES da aparencia nova, e o corpo novo espera a virada no cliente. Ver
        /// `GameServer.SagaDoMajin.cs`.
        /// </summary>
        CenaDoMajin = 122,

        /// <summary>
        /// (2026-10-16) A SANIDADE DO CORRUPTED MAJIN, so pro dono do corpo: `byte sanidade` (0 a 100; 255 = este corpo nao tem a
        /// barra) + `bool insano`. Nao ha barra na tela -- o dono: *"esquece a barra na tela kkkk eu esqueci q ele ja falou q a tela
        /// vai tendo um efeito q representa a loucura"* --, quem desenha e o `Client/LoucuraNaTela.cs`. So sai quando muda de um ponto.
        /// </summary>
        Loucura = 123,

        /// <summary>
        /// (2026-10-18) O TANQUE DA NAVE QUE EU VEJO, so pra mim: `byte modo` (0 = nenhuma -- a barra some; 1 = estou ao leme; 2 = estou
        /// observando) + `string nome da nave` + `float nivel` + `float capacidade` + `float porSegundo` (o que a ultima volta de um
        /// segundo gastou -- como a <see cref="Mineracao"/> mostra o que o ultimo segundo rendeu). Sai ao embarcar e ao desembarcar, ao
        /// abastecer, no instante em que o tanque seca e uma vez por segundo enquanto se pilota ou observa. Quem desenha e o
        /// `Client/PainelDeCombustivel.cs`; a regra mora no `GameServer.Combustivel.cs`.
        /// </summary>
        Combustivel = 124,

        /// <summary>
        /// (2026-10-18) ESTOU OBSERVANDO UMA NAVE DE FORA: `int nave` (0 = acabou) + `string tipo` + `int piloto` (0 = ninguem ao leme). O
        /// corpo ficou de pe na ponte; o cliente esconde o meu, larga o teclado e segue a nave -- o corpo do piloto quando ha um (e nele
        /// que a nave e desenhada), ou o ponto que o servidor manda, com a nave desenhada no proprio olho (e a dela, parada no pacote de
        /// <see cref="Construcoes"/> com o id `-nave`, sai da tela). Sai ao comecar, ao acabar e quando o leme troca de mao. Ver
        /// `GameServer.NaveObservar.cs`.
        /// </summary>
        Observando = 125,

        /// <summary>
        /// (2026-10-18) O MEU CORPO FOI POSSUIDO PELO NEO TUFFLE: `int possessor` (0 = acabou). Quem anda no meu lugar e o corpo dele, com
        /// a minha cara e o cabelo branco-acinzentado; o meu fica escondido. O cliente esconde o meu boneco, larga o teclado e segue o
        /// corpo do possessor -- eu so assisto. Sai ao entrar e ao sair. Ver `GameServer.NeoTuffle.cs`.
        /// </summary>
        Possuido = 126,

        /// <summary>
        /// (2026-10-19) ALGUEM ESTA DANDO PODER A ALGUEM AQUI: `int doador` + `int alvo`. Sai a cada dose do `Give_Power` (0,2 s) pra quem
        /// esta na zona e perto de um dos dois, e cada pacote e um FOLEGO da corrente: o cliente solta as bolinhas verdes do DU
        /// (`Give Power.dmi`) do doador ao alvo enquanto eles chegam, e para sozinho quando param. Ver `GameServer.CorrenteDePoder.cs` e
        /// `Client/CorrenteDePoder.cs`.
        /// </summary>
        DandoPoder = 127,

        /// <summary>
        /// A LETRA do anel do treino focado: <c>byte letra</c>, <c>int prazoMs</c> (o que ainda falta,
        /// pra o anel fechar) e <c>byte veredito</c> (0 letra nova, 1 o aperto anterior acertou, 2 errou).
        /// O veredito so pinta a tela. Quem somou o BP foi o servidor, no passe do treino.
        /// </summary>
        // (2026-12-17, o pedido 420) So nos robos seguem mais tres int, rodada, pausa em ms e campo em x.
        TreinoFocado = 155,

        /// <summary>
        /// A RESPIRACAO da meditacao focada: <c>long inicio</c>, <c>int periodoMs</c>, <c>long agora</c>
        /// (os tres no relogio do servidor, pra o marcador andar na fase que ele julga) e <c>byte veredito</c>.
        /// </summary>
        Respiracao = 156,

        /// <summary>
        /// O FOCO ligou, pausou ou desligou: <c>byte modo</c> (0 ninguem, 1 treino, 2 meditacao),
        /// <c>byte pausado</c>, <c>double bonus</c>. O bonus e o que o servidor esta pagando.
        /// </summary>
        Foco = 157,

        /// <summary>
        /// (2026-10-27) AS LINGUAS DO CORPO (o pedido 118): <c>string</c> a lingua do say, <c>byte n</c> e, por lingua, <c>string id</c>,
        /// <c>float maestria</c> (0..1) e <c>bool ensinada</c>. Sai quando muda (a escolha, o ensino, o aprendizado ouvindo).
        /// </summary>
        Linguas = 183,
    }

    /// <summary>
    /// (2026-10-19) AS MARCAS DO FROST DEMON MUTANTE no fim do <see cref="S2C.Forma"/> -- um byte proprio, depois do dominio.
    /// `MarcaInstavel`: a forma em que ele ENTROU nao se segura (a cena e a vermelha do DM, `Cinematicas.NoDegrau`).
    /// `MarcaDescontrolado`: o ki dele esta fora de controle, e a aura ameacadora vermelha fica colada no corpo (`fd_menacing_red`).
    /// `MarcaViradaDoDescontrole`: o ki travou (ou destravou) AGORA -- so o pacote do instante em que o motor muda o estado a leva
    /// (`GameServer.AnunciarDescontrole`), e e por ela que o `chargeaura.wav` do DM (`icer.dm:63`) toca uma vez so: o pacote de
    /// estado de quem chega na zona traz o descontrole e nao a virada, e o recem-chegado nao ouve o que aconteceu antes dele.
    /// Zero pra todo corpo que nao e Mutante. Quem escreve e o `GameServer.MarcasDoFrost`.
    /// </summary>
    public const byte MarcaInstavel = 1, MarcaDescontrolado = 2, MarcaViradaDoDescontrole = 4;

    /// <summary>
    /// O QUE E ESTA COISA no pacote <see cref="S2C.Esferas"/>.
    ///
    /// Byte explicito em vez de numero magico (a alternativa era "numero 0 = estatua, 8 = dragao"):
    /// um discriminador que se le e um discriminador que ninguem quebra por engano seis meses depois.
    /// </summary>
    public enum CoisaDeEsfera : byte
    {
        /// <summary>A `obj/DragonStatue` -- o set inteiro pendurado nela.</summary>
        Estatua = 0,

        /// <summary>Uma das sete `obj/DB`, com o numero de estrelas em `numero`.</summary>
        Esfera = 1,

        /// <summary>O `obj/DragonObject` -- 256x353 px, de pe por pouco tempo.</summary>
        Dragao = 2,
    }

    /// <summary>
    /// A ESCALA DO SPRITE DE UM TIRO, em 1/20 -- o `A.transform *= wavemult` do DM (`beams.dm:149`).
    ///
    /// UM BYTE, e nao um float: o `wavemult` do jogo inteiro vive entre 1 e 4 (o maior e o Final
    /// Flash), o passo de 0,05 e menor que um pixel num sprite de 32, e o teto de 12,75 e o triplo
    /// do maior que existe. Quatro bytes de float seriam tres bytes pra descrever precisao que
    /// nenhuma tela mostra.
    ///
    /// O CLAMP E DOS DOIS LADOS de proposito. Piso em 1/20 (e nao zero) porque escala zero e um tiro
    /// INVISIVEL -- uma tecnica futura com `MultDeOnda` mal preenchido apagaria o proprio efeito, e
    /// esse e o tipo de defeito que so aparece jogando. Ver <see cref="DeEscalaDeProjetil"/>.
    /// </summary>
    public static byte EscalaDeProjetilEmByte(double escala) =>
        (byte)Math.Clamp(Math.Round(escala * 20), 1, 255);

    /// <summary>O caminho de volta do <see cref="EscalaDeProjetilEmByte"/>.</summary>
    public static float DeEscalaDeProjetil(byte b) => b / 20f;

    /// <summary>O que viaja no <see cref="S2C.Gesto"/>. Ver la.</summary>
    public enum GestoDoCorpo : byte
    {
        /// <summary>O sopro pegou alguem: pose de tiro + `scouterexplode.ogg` (`Kiai.dm:16,53`).</summary>
        Kiai = 1,
        /// <summary>O sopro saiu no vazio e virou lamina: o mesmo, mais `fire_kiblast.wav` (`Kiai.dm:37`).</summary>
        KiaiComLamina = 2,
        /// <summary>
        /// A tecla X desceu alguma coisa (o Ki que excedia, ou um estagio da forma): `descend.wav`
        /// (`Power Control.dm:68`). SO O SOM -- este gesto nao veste pose nenhuma.
        /// </summary>
        Descer = 3,
        /// <summary>
        /// (v0.3.0) O SPIN ATTACK: o corpo da a volta inteira (360 graus) na tela de quem ve, em <see cref="GiroMs"/> -- o dono:
        /// *"na skill chute giratorio/spin kick faca o personagem realmente dar um 360 pra representar o giro"*. A pose de
        /// golpe vai pelo snapshot (`AtaqueAte`); este gesto so manda o desenho girar (`CharacterVisual.Girar`).
        /// </summary>
        Giro = 4,
        /// <summary>
        /// (v0.3.1) A GENKIDAMA SE ERGUE: so o som, `spiritbomb.wav` (`SpiritBomb.dm:41`). A bola nasce na mao SEM o gesto de
        /// tiro (`GameServer.Disparar`, `naMao`): o soco e o do lancamento, e a pose dele vai pelo snapshot.
        /// </summary>
        ErgueAGenkidama = 5,
        /// <summary>
        /// (v0.3.2) A DEATH BALL SE ERGUE: so o som, `deathball_charge` (`DeathBall.dm:39`). Como a Genkidama, a bola nasce na mao
        /// SEM o gesto de tiro: o soco e o do lancamento, e a pose dele vai pelo snapshot.
        /// </summary>
        ErgueADeathBall = 6,
        /// <summary>(v0.3.2) A DEATH BALL CRESCEU UM ESTAGIO: so o som, `chargeincrease.ogg` (`DeathBall.dm:83`).</summary>
        CresceADeathBall = 7,
        /// <summary>
        /// (2026-12-23, o pedido 481) O GOLPE DESENHADO SEM RELATO: o vislumbre do embate de zanzoken e o soco no saco de pancada. Sem som. Sao
        /// quatro valores, este mais o numero do golpe (0 a 3) -- ver <see cref="ProximoGolpe"/>.
        /// </summary>
        Golpe = 8,
    }

    /// <summary>O primeiro byte do <see cref="S2C.GodKi"/>: como esta o ki divino deste personagem.</summary>
    [Flags]
    public enum BitsDoGodKi : byte
    {
        Nenhum = 0,
        /// <summary>O ki divino ja despertou nele (`godki.awakened`).</summary>
        Desperto = 1,
        /// <summary>Ainda nao despertou, e o BP base ja alcanca o requisito PESSOAL: o medidor anda.</summary>
        AlcancaORequisito = 2,
        /// <summary>Esta num chao de atmosfera divina (a resposta do servidor; o cliente tira a mesma da seed).</summary>
        NaAtmosfera = 4,
    }

    /// <summary>Os dois instantes de um ataque de ki. Ver <see cref="S2C.Projetil"/>.</summary>
    public enum ProjetilSub : byte
    {
        /// <summary>
        /// Saiu da mao de alguem: id do tiro, id do dono, tipo, a ARTE, a ESCALA e onde. O cliente ja
        /// pode desenha-lo antes do primeiro snapshot chegar.
        ///
        /// ============================ POR QUE A ARTE VIAJA AQUI E NAO NO SNAPSHOT ============================
        /// A pergunta *"que folha este tiro desenha"* nao muda depois do disparo -- e ela nao e
        /// derivavel do que ja viaja: o <see cref="ProjetilState.Tipo"/> tem DOIS BITS e responde
        /// como o tiro se COMPORTA (raio, bola, teleguiada), nao com que arte; e o id da tecnica nao
        /// esta em pacote nenhum. Com vinte e quatro tecnicas atirando por tres tipos, derivar
        /// significaria desenhar Kamehameha, Masenko e Galick Ho identicos.
        ///
        /// Entao ela entra AQUI: **3 bytes por disparo** (`ushort` da arte + `byte` da escala), no
        /// canal confiavel, uma vez. Alargar o `Tipo` do <see cref="ProjetilState"/> teria custado o
        /// mesmo dado por tiro POR TIQUE POR ZONA, a 30 Hz -- e o orcamento do snapshot e o que esse
        /// struct inteiro existe pra defender.
        /// ==============================================================================================
        /// </summary>
        Nasceu = 0,

        /// <summary>
        /// Acabou: id do tiro, o motivo (<c>Core.Combat.FimDeProjetil</c>) e onde. O motivo escolhe o
        /// efeito -- estouro em corpo, lasca em parede, apagar no ar.
        /// </summary>
        Morreu = 1,

        /// <summary>
        /// FOI CORTADO (dono, 2026-09-07): alguem encostou no tronco. Id do feixe de ca + a cabeca NOVA
        /// dele, e o id do feixe de la (zero se nao coube) + a cauda com que ele nasceu. Os dois pontos
        /// vao aqui, e nao so no snapshot, porque o cliente INTERPOLA cabeca e cauda: sem este aviso a
        /// cabeca velha escorregaria de volta ate o corte por um quarto de segundo. O `Nasceu` da parte
        /// de la vem ANTES, no mesmo canal confiavel.
        /// </summary>
        Cortou = 2,
    }

    /// <summary>
    /// QUE DISPUTA E ESTA -- o primeiro byte do <see cref="ClashSub.Comecou"/>.
    ///
    /// ============================ UM OPCODE, TRES DISPUTAS ============================
    /// O ZanzoClash e o embate de ki sao a MESMA conversa no fio: comecou, letra, placar, veredito,
    /// acabou. Dar opcode proprio ao segundo duplicaria as cinco mensagens, os cinco eventos do
    /// cliente e a tela inteira do quick time event -- e a instrucao desta camada foi explicita:
    /// *"nao escreva um segundo embate; generalize se precisar"*.
    ///
    /// O que muda entre eles e SO O VOCABULARIO na tela (o titulo, a dica e a frase do desfecho), e
    /// pra isso um byte basta. O `Placar` serve os dois porque um cabo de guerra e um cabo de guerra:
    /// no ZanzoClash sao pontos meus contra pontos dele, no embate de ki e o medidor de 0 a 100
    /// contra o que falta dele -- a barra desenha `meus / (meus + dele)` nos dois casos.
    /// ==================================================================================
    /// </summary>
    public enum TipoDeEmbate : byte
    {
        /// <summary>ZANZO CLASH: dois corpos rapidos demais pra vista. Ver `GameServer.ZanzoClash.cs`.</summary>
        Velocidade = 0,

        /// <summary>Dois FEIXES se encontrando no ar. `BeamClash.dm`.</summary>
        FeixeContraFeixe = 1,

        /// <summary>Um feixe contra as MAOS de quem aguenta. Ver `EmbateDeKi.PoderDeSegurar`.</summary>
        FeixeContraGuarda = 2,

        /// <summary>
        /// A DANCA DA FUSAO. Ver `GameServer.Fusao.cs`.
        ///
        /// ============================ ELA E A UNICA QUE NAO E CABO DE GUERRA ============================
        /// Nos outros tres, o placar de um e o buraco do outro e alguem sai perdendo. Aqui **os dois
        /// ganham juntos ou os dois saem estragados**: o placar sao os passos acertados de cada um, e
        /// o desfecho e o mesmo pros dois lados. O byte entra nesta enum mesmo assim porque a CONVERSA
        /// e identica (comecou, letra, placar, veredito, acabou) -- o que ele muda e so o vocabulario
        /// da tela, que e exatamente pra isso que este byte existe.
        /// ==========================================================================================
        /// </summary>
        Fusao = 3,
    }

    /// <summary>Os momentos de um embate -- ZanzoClash e colisao de ki. Ver <see cref="S2C.Clash"/>.</summary>
    public enum ClashSub : byte
    {
        /// <summary>
        /// Comecou. PESSOAL, um pacote por lutador: o <see cref="TipoDeEmbate"/>, eu, o outro,
        /// quantos ms dura, quanto vale cada acerto MEU e quanto vale cada acerto DELE (a vantagem
        /// de poder).
        /// </summary>
        Comecou = 0,
        /// <summary>Uma tecla nova: a letra (byte ASCII) e o prazo em ms.</summary>
        Tecla = 1,
        /// <summary>O placar: os meus pontos e os dele, pra barra de cabo de guerra.</summary>
        Placar = 2,
        /// <summary>
        /// Um baque em (x, y). No ZanzoClash e o cruzamento invisivel dos dois corpos; no embate de
        /// ki e o ponto de encontro estourando -- que ANDA, e por isso o ponto viaja no pacote.
        /// </summary>
        Baque = 3,

        /// <summary>
        /// Acabou: quem venceu e quem perdeu. **Os dois zerados = EMPATE** (`draw()` do
        /// `BeamClash.dm:355`), que so o embate de ki produz: no ZanzoClash o desempate por poder
        /// garante que sempre ha um vencedor.
        ///
        /// **SEM VENCEDOR E COM "PERDEDOR" = ELE SAIU DE LADO** (dono, 2026-10-12): so a disputa de
        /// guarda produz isso -- quem segurava o raio com as maos deu o passo atravessado e a disputa
        /// fechou sem ninguem levar nada (`GameServer.SairDeLadoDaDisputa`). O segundo campo e quem
        /// saiu. Vem pelo MESMO pacote, e nao por um momento novo, pra que tudo que ja ouve o fim de
        /// um embate (o teclado destravado, o corpo solto, a tela do quick time event) o ouca igual.
        /// </summary>
        Acabou = 4,

        /// <summary>
        /// UM VISLUMBRE: os dois corpos aparecem por um instante, trocando um golpe, e somem de
        /// novo. Um byte -- 1 aparece, 0 some.
        ///
        /// So os DOIS recebem: quem assiste ja ve pelo `Oculto` do snapshot, que e a mesma
        /// verdade e chega pelo mesmo caminho de sempre. Este pacote existe porque o corpo LOCAL
        /// nao vem por snapshot -- quem esta no embate esconde o proprio boneco por conta.
        /// </summary>
        Vislumbre = 5,

        /// <summary>
        /// O VEREDITO DA LETRA QUE EU ACABEI DE APERTAR -- um byte, 1 acertei, 0 errei.
        ///
        /// ============================ POR QUE NAO DA PRA DEDUZIR DO PLACAR ============================
        /// O cliente sabe que letra foi pedida e que tecla ele mandou, mas quem JULGA e o servidor
        /// (de proposito -- ver `TeclaDoEmbate`), e ele julga tambem o PRAZO: uma letra certa que
        /// chega tarde e um erro, e daqui nao da pra saber disso.
        ///
        /// Deduzir do placar tambem nao serve: ele chega pros dois lados a cada mudanca, entao o
        /// meu placar tambem mexe quando o OUTRO acerta -- eu piscaria verde pelo acerto dele.
        ///
        /// E PESSOAL: so quem apertou recebe. O adversario nao tem o que fazer com isso.
        /// ==============================================================================================
        /// </summary>
        Julgou = 6,

        /// <summary>
        /// O PODER DE ALGUEM MUDOU NO MEIO DA DISPUTA DE KI: dois floats, quanto vale agora cada
        /// empurrao MEU e cada empurrao DELE. PESSOAL, como o <see cref="Comecou"/>.
        ///
        /// A vantagem ia so no `Comecou` porque era calculada uma vez. Agora ela acompanha o BP de
        /// cada um (uma transformacao no meio vira o encontro), e a frase da tela que diz "voce e mais
        /// forte" precisa acompanhar junto -- senao o jogador le uma coisa e o medidor faz outra.
        /// So viaja quando a razao muda de verdade (ver `GameServer.AvisarSeOPoderMudou`).
        /// </summary>
        Poder = 7,

        /// <summary>
        /// VOCE SEGURA ESTE RAIO COM AS MAOS, E PODE SAIR DE LADO (dono, 2026-10-12): o eixo do raio,
        /// um vetor unitario. PESSOAL e so da disputa de guarda -- vai pro lado das MAOS, logo depois
        /// do <see cref="Comecou"/>.
        ///
        /// E a licenca que faz o corpo local dar passo dentro de um embate (em todos os outros ele
        /// fica plantado), e o numero com que ele decide QUAL passo dar: so o atravessado ao raio, pela
        /// mesma pergunta com que o servidor fecha a disputa (`KiContraCorpo.PassoAtravessado`). O fim
        /// vem pelo <see cref="Acabou"/> de sempre.
        /// </summary>
        SaidaDeLado = 8,
    }

    /// <summary>
    /// UMA PORTA MUDOU DE ESTADO -- ou, com <paramref name="completo"/>, ESTA E A LISTA INTEIRA.
    ///
    /// O mesmo pacote serve pros dois casos de proposito. Entrar numa zona precisa do estado de
    /// TODAS as portas dela (senao uma que ficou aberta apareceria fechada pra quem chega), e uma
    /// porta que abre precisa de uma mensagem so. Dois pacotes pra isso seriam duas leituras a
    /// manter em sincronia -- e a lista completa e minuscula: 99 portas no jogo INTEIRO, no maximo
    /// 29 numa zona (Namek), e so as ABERTAS viajam.
    ///
    /// `completo = 1` quer dizer "feche tudo que nao estiver aqui". E o que devolve o mapa ao
    /// estado de arquivo antes de aplicar o que o servidor sabe -- ver `ZoneCollision.FecharTudo`.
    /// </summary>
    /// <summary>
    /// A mascara de feridas: cinco bytes crus. Ver <see cref="Protocol.S2C.Feridas"/>.
    ///
    /// Escrita e leitura no MESMO lugar de proposito: o formato tem cinco campos anonimos e um
    /// leitor escrito noutro arquivo e um leitor que vai destoar quando o corpo ganhar uma zona.
    /// </summary>
    public static void PutFeridas(this NetDataWriter w, Jandirus.Core.Combat.MascaraDeFeridas m)
    {
        for (int i = 0; i < Jandirus.Core.Combat.MascaraDeFeridas.Zonas; i++) w.Put(m.Bruto(i));
        w.Put(m.AmputadosBruto);   // os quatro membros que somem quando arrancados
    }

    public static Jandirus.Core.Combat.MascaraDeFeridas GetFeridas(this NetDataReader r) =>
        new(r.GetByte(), r.GetByte(), r.GetByte(), r.GetByte(), r.GetByte(), r.GetByte());

    public static void PutPortas(this NetDataWriter w, bool completo, IReadOnlyList<(int X, int Y, bool Aberta)> portas)
    {
        w.Put(completo);
        w.Put((ushort)Math.Min(portas.Count, ushort.MaxValue));
        for (int i = 0; i < portas.Count && i < ushort.MaxValue; i++)
        {
            w.Put((ushort)portas[i].X);
            w.Put((ushort)portas[i].Y);
            w.Put(portas[i].Aberta);
        }
    }

    public static (bool Completo, List<(int X, int Y, bool Aberta)> Portas) GetPortas(this NetDataReader r)
    {
        bool completo = r.GetBool();
        int n = r.GetUShort();
        var l = new List<(int, int, bool)>(n);
        for (int i = 0; i < n; i++) l.Add((r.GetUShort(), r.GetUShort(), r.GetBool()));
        return (completo, l);
    }

    /// <summary>
    /// O QUE O PERSONAGEM SABE FAZER, em bits. E o que decide quais ABAS existem no menu.
    ///
    /// No BYOND essa decisao era espalhada (`if(savant.gotsense) register_html_tab("Sense")`,
    /// `if(hasnav) tabs += "Nav"`, `if(scouteron) Sense vira Scan`). Aqui e um campo so, que o
    /// servidor preenche -- o cliente nunca decide sozinho que tem uma habilidade.
    /// </summary>
    [Flags]
    public enum Poder : uint
    {
        Nenhum = 0,
        Sense = 1 << 0,      // aprendeu a skill: a aba "Sense" passa a existir
        Scouter = 1 << 1,    // scouter equipado. G controla o visor sem trocar a aba Sense.
        Nav = 1 << 2,        // nav system: a aba "Nav" e o minimapa do espaco
        Admin = 1 << 3,
    }

    /// <summary>
    /// ============================ AS DEZENOVE PERICIAS DE KI, NUMA ORDEM SO ============================
    /// A aba Ki do menu (`HtmlUI.dm:507-525`, `ui_tab_ki`) imprimia os contadores de dominio e de tecnica
    /// de Ki da ficha -- `kiawarenessskill`, `beamskill`... -- e este port nunca os mandava pro cliente.
    /// Eles viajam no FIM da ficha lenta (<see cref="AtributosState.Pericias"/>), como floats, porque mudam
    /// devagar (um degrau de skill, um tiro que rendeu) e so uma aba os le.
    ///
    /// A ORDEM DO FIO E ESTA TABELA, e ela mora num lugar so de proposito: o servidor a percorre pra ENCHER
    /// o vetor (`Le` le a ficha) e o cliente a percorre pra ROTULAR cada barra (`Campo` passa pelo
    /// `NomesLegiveis.Campo`, que e quem traduz `kiawarenessskill` em "percepcao de Ki"). Duas listas, uma
    /// de cada lado, seriam a versao que envelhece calada: um campo trocado de posicao num lado e a tela
    /// escreveria o numero de uma pericia debaixo do nome de outra, sem erro nenhum.
    ///
    /// SAO SO AS DE KI. O `ui_tab_ki` do DM tambem listava as de corpo a corpo e de armas (`tactics`,
    /// `swordskill`, `axeskill`...), e o port nao tem esses campos: nao se inventa contador pra desenhar
    /// zero. O `kiarmor` entra (o unico dos dezenove que aquele painel nao imprimia) porque e o contador
    /// da armadura de Ki da mesma familia, e a Ki Armor do port o escreve.
    /// ================================================================================================
    /// </summary>
    public static readonly (string Campo, Func<Jandirus.Core.Stats.Fighter, double> Le)[] PericiasDeKi =
    [
        // ---- o DOMINIO de Ki: os contadores da arvore da Mente (Mind.dm) e o voo ----
        ("kiawarenessskill",   f => f.kiawarenessskill),
        ("kicirculationskill", f => f.kicirculationskill),
        ("kicontrolskill",     f => f.kicontrolskill),
        ("kiefficiencyskill",  f => f.kiefficiencyskill),
        ("kigatheringskill",   f => f.kigatheringskill),
        ("kieffusionskill",    f => f.kieffusionskill),
        ("kibuffskill",        f => f.kibuffskill),
        ("flightability",      f => f.flightability),
        // ---- as TECNICAS de Ki: as familias de tiro, o debuff, a defesa e a armadura ----
        ("beamskill",          f => f.beamskill),
        ("blastskill",         f => f.blastskill),
        ("kiaiskill",          f => f.kiaiskill),
        ("chargedskill",       f => f.chargedskill),
        ("guidedskill",        f => f.guidedskill),
        ("homingskill",        f => f.homingskill),
        ("targetedskill",      f => f.targetedskill),
        ("volleyskill",        f => f.volleyskill),
        ("kidebuffskill",      f => f.kidebuffskill),
        ("kidefenseskill",     f => f.kidefenseskill),
        ("kiarmor",            f => f.kiarmor),
    ];

    /// <summary>Quantas das dezenove sao DOMINIO (as primeiras da tabela); o resto e TECNICA. A aba Ki corta aqui.</summary>
    public const int PericiasDeDominio = 8;

    /// <summary>
    /// (v0.3.0) O EFEITO DA TRAVA DE TECNICA (`S2C.Efeito`, enquanto durar): a Genkidama, a Death Ball ou uma rajada do lote
    /// G12 seguram o corpo, e o cliente para de prever o passo (`LocalPlayer.PorQueNaoAnda`). Quem manda e o
    /// `GameServer.AvisarAsTravasG12`. Mesmo canal do `torneio_espera`.
    /// </summary>
    public const string EfeitoDaTravaDeTecnica = "tecnica_preso";

    /// <summary>
    /// (2026-11-05, o pedido 230) O EFEITO DO TEMPO PARADO (`S2C.Efeito`, enquanto durar): o Guldo parou o tempo no planeta -- o cliente para de
    /// prever o passo e de agir (`LocalPlayer.PorQueNaoAnda`) e pinta o mundo de marrom por baixo da UI (`FiltroDoTempoParado`). Quem manda e o
    /// `GameServer.TempoParado.cs`. Mesmo canal do `torneio_espera`.
    /// </summary>
    public const string EfeitoDoTempoParado = "tempo_parado";

    /// <summary>
    /// A FICHA QUE QUASE NAO MUDA: os oito atributos e o resto do que o painel de status
    /// mostrava. Vai num pacote separado do <see cref="SheetState"/> de proposito -- aquele sai
    /// varias vezes por segundo porque carrega vida e Ki, e atributo so muda quando se treina.
    ///
    /// Sao os `R...` do original (`Rphysoff`, `Rphysdef`, ...): o valor DEPOIS dos modificadores
    /// raciais e de classe, que e o que o `ui_tab_stats` lia.
    /// </summary>
    public struct AtributosState
    {
        public float PhysOff, PhysDef, KiOff, KiDef, Technique, KiSkill, Speed, Esoteric;
        public float Willpower, Stamina;
        public uint Poderes;
        public int Idade;

        /// <summary>(2026-12-23, o pedido 482) O tamanho que vale agora nos atributos, e o escolhido na criacao. Ver `Core.Races.Tamanhos`.</summary>
        public Tamanho Tamanho, TamanhoEscolhido;

        /// <summary>
        /// (2026-10-17) OS MESES VIVIDOS RUMO AO PROXIMO ANO, de 0 a 9 -- os decimos do `Age` do DM. (2026-12-02, o pedido 281) Cada um vale
        /// 36 min de relogio (`Envelhecimento.MsPorMes`). O cartao do calendario da aba World diz quanto falta pro aniversario.
        /// </summary>
        public byte MesesDaIdade;
        public string Raca;

        /// <summary>
        /// A LINHAGEM ("Genie", "Ogre", ...). Entrou pra <c>Core.Combat.VisaoDoInvisivel</c>: o Demigod
        /// so enxerga a lamina de ar do Kiai na linhagem Genie (`statdemi.dm:48`), e ate aqui o cliente
        /// nao sabia a propria linhagem. Ao lado da raca, que e a outra metade da mesma pergunta.
        /// </summary>
        public string Classe;

        /// <summary>Em que forma estou (o id de <c>Core.Forms.Forma</c>). 0 = base.</summary>
        public ushort FormaAtual;

        /// <summary>
        /// Quanto domino de CADA forma que ja toquei. Vai aqui, e nao num pacote proprio,
        /// porque maestria muda devagar (100% leva ~3h dentro da forma) -- e exatamente o
        /// perfil da ficha lenta.
        /// </summary>
        public (ushort Forma, float Pct)[] Maestrias;

        /// <summary>
        /// A DISCIPLINA DIVINA: 0 = nenhuma, 1 = Ultra Instinto, 2 = Poder da Destruicao.
        ///
        /// Vem junto da ficha lenta pelo mesmo motivo das maestrias: as duas energias mudam em
        /// fracoes por segundo, nao por quadro. E o cliente precisa DAS DUAS -- a REAL pra saber
        /// quais botoes existem, a ATUAL pra mostrar quanto resta antes de a passiva virar enfeite.
        /// </summary>
        public byte Disciplina;
        public float DiscReal, DiscAtual;
        public bool DiscLigada;

        /// <summary>
        /// ============================ O MULTIPLICADOR DE TREINO, E AS PARTES DELE ============================
        /// <see cref="GanhoDeTreino"/> e o `bp_gain_mult()` do DM (`HtmlUI.dm:108`) ja calculado pelo
        /// SERVIDOR: quantas vezes o treino de agora rende, comparado com uma sessao neutra
        /// (gravidade 1, sem peso, fora de zona especial).
        ///
        /// **Ele vem pronto, e nao em pedacos pro cliente montar.** Peso, gravidade e Sala do Tempo
        /// entram numa formula que ja existe uma vez no `Core`
        /// (`Fighter.MultiplicadorDeGanho`); refaze-la aqui seria a segunda copia que a PARTE 3 do
        /// plano manda evitar -- e a copia do CLIENTE e sempre a que envelhece calada, porque so o
        /// servidor tem `Egains`, `GravMastered` e `zoneGainMult`.
        ///
        /// Os quatro campos ao lado sao os PEDACOS, e eles existem so pra a frase entre parenteses:
        /// "2800x (10x grav · 1,4x pesos · Sala 280x)". Sem eles o jogador leria um numero magico e
        /// nao saberia o que mudar pra ele subir -- que e o mesmo que nao mostrar nada.
        ///
        /// <see cref="Esmagamento"/> e a razao de esmagamento (gravidade/maestria, ou o peso, o que
        /// for pior). Ela e o AVISO da conta: acima de 1 o corpo perde vida e velocidade, e a partir
        /// de `Core.Stats.Esmagamento.RazaoQuePrende` ele fica preso no chao -- e o cliente le este
        /// mesmo campo pra parar de tentar andar, em vez de brigar com as correcoes do servidor.
        /// ==================================================================================================
        /// </summary>
        public float GanhoDeTreino, Gravidade, PesoMult, ZonaMult, Esmagamento;

        /// <summary>
        /// O pedaço do VIGOR no ganho de BP (`StamBPGainMod`): 1,25 com o tanque em 62,5% ou mais,
        /// 1 por volta da metade, 0,5 no fundo. Já está dentro de <see cref="GanhoDeTreino"/>; viaja
        /// solto pra a pílula "Nx vigor" do painel.
        /// </summary>
        public float VigorMult;

        /// <summary>
        /// (2026-10-16) O BONUS DE PODER DA ACLIMATACAO -- o `gravFelt` do corpo quando ele domina mais gravidade do que a do
        /// chao (1 = nenhum). A aba de Formas o mostra como "Aclimatado +N% nesta gravidade". Ocupa no fio o lugar da antiga
        /// `GravEfetiva` (a gravidade com a folga da aclimatacao), que saiu quando a aclimatacao deixou de mexer no treino.
        /// </summary>
        public float Aclimatacao;

        /// <summary>
        /// (2026-10-23) A ASCENSAO -- o `Fighter.BPBoost` de agora (1 = nenhuma): o bonus de poder das racas sem transformacao, pelo BP
        /// base (`Core.Races.Ascensao`). A aba de Formas o mostra como a linha "Ascensão". No FIM do pacote, depois do vigor.
        /// </summary>
        public float Ascensao;

        /// <summary>
        /// (2026-10-26) O KARMA DESTE PERSONAGEM (`ServerPlayer.Karma`, -100 a 100) -- a linha "Karma" da aba Stats (o pedido 106 do dono). No
        /// FIM do pacote, depois da Ascensao.
        /// </summary>
        public short Karma;

        /// <summary>
        /// (2026-10-26) A REPUTACAO DESTA CONTA COM O POVO DO PLANETA ONDE O CORPO ESTA (`GameServer.ReputacaoDe`, -200 a 200) -- o cartao
        /// "Reputação" da aba World (o pedido 106). <see cref="TemReputacao"/> falso = o lugar nao e um mundo com povo (o espaco, um interior,
        /// o Outro Mundo), e o cartao nao existe.
        /// </summary>
        public bool TemReputacao;
        public float Reputacao;

        /// <summary>
        /// (2026-12-02, o pedido 281) O PEDACO DA IDADE no ganho de BP (`Fighter.GanhoDaIdade`): 0,75 depois do auge da raca, 1 antes
        /// (e no morto). Ja esta dentro de <see cref="GanhoDeTreino"/>; viaja solto pra a pilula "Nx idade" do painel. No FIM do
        /// pacote, depois da Reputacao.
        /// </summary>
        public float IdadeMult;

        /// <summary>
        /// (2026-12-11, o pedido 361) O GANHO AUTOMATICO DOS PESOS, em decimos de multiplicador: o escolhido (`Fighter.pesoAlvo`; 0 = desligado)
        /// e o que o peso vestido da no 100% nesta gravidade (0 sem peso). A mochila escreve com eles o botao "Ganho automatico" e os ganhos
        /// que a escolha oferece. No FIM do pacote, depois da idade.
        /// </summary>
        public byte PesoAlvo;
        public byte PesoAlvoMax;

        /// <summary>Quantos kg dos pesos estao NO CORPO agora (`Fighter.Weighted`): a aba Equip escreve "vestindo X kg".</summary>
        public float PesoKg;

        /// <summary>
        /// ============================ A SESSAO DA SALA DO TEMPO ============================
        /// <see cref="SalaFase"/>: 0 = nao esta na Sala, 1 = sessao rendendo, 2 = acabou e a janela
        /// de saida esta aberta, 3 = PRESO. <see cref="SalaMinutos"/> sao os minutos REAIS que
        /// faltam pra a fase virar (a sessao acabar, ou a porta trancar).
        ///
        /// **ELES VEM PRONTOS, e pelo mesmo motivo do multiplicador acima**: o cliente nao tem o
        /// relogio do mundo do servidor, nao sabe quantos dias in-game a sessao gastou e nao pode
        /// saber quando a janela foi armada (ela e um estado vivo do servidor). Uma conta de tempo
        /// duplicada seria a que atrasa e mostra "restam 2 minutos" pra alguem que ja esta preso.
        ///
        /// A CONTA E EM DIAS IN-GAME do lado de la (ver `Core/World/SalaDoTempo.cs`); o que viaja e
        /// minuto real porque e o que se le num relogio -- ninguem conta a propria vida em dias de
        /// um planeta de 24 minutos.
        /// ================================================================================
        /// </summary>
        public byte SalaFase;
        public float SalaMinutos;

        /// <summary>
        /// AS DEZENOVE PERICIAS DE KI, na ordem de <see cref="PericiasDeKi"/> -- o que a aba Ki desenha.
        /// Sempre dezenove no fio (o escritor completa com zero); nulo so antes do primeiro pacote.
        /// </summary>
        public float[] Pericias;

        /// <summary>
        /// (2026-10-18) QUAL PESO ESTA NO CORPO -- o id inteiro dele (`Fighter.pesoVestido`; vazio = nenhum). O maximo e a arte de cada
        /// peso viajam no id dele (`PesoDeTreino`): a mochila e a aba Equip os leem de la, e daqui so sai qual deles esta vestido. Vai no
        /// FIM do pacote, depois das pericias, no lugar da arte unica de antes.
        /// </summary>
        public string PesoVestido;

        /// <summary>
        /// (2026-10-18) Quantas melhorias, DESDE A FABRICA, levam o maximo de um peso a passar do limite do corpo (`PesoDeTreino.DegrausDoCorpo`)
        /// -- cada peso desconta o proprio nivel pro botao "Ate o limite" dele.
        /// </summary>
        public byte PesoDegrausDoCorpo;

        /// <summary>
        /// (v0.3.0) O SANGUE DO BIO-ANDROIDE: as racas doadoras, `"Saiyan+Majin"` (vazio pra quem nao e bio). E o que a aba de
        /// aprendizado junta a <see cref="Raca"/> pra abrir as arvores raciais das doadoras -- ver `Core.Races.SangueDoBio`.
        /// No FIM do pacote, depois do botao dos pesos.
        /// </summary>
        public string Sangue;

        /// <summary>
        /// (v0.3.0) A PORCENTAGEM GUARDADA DOS PESOS (`Fighter.pesoPct`, 0 a 100; zero = nunca escolhida): o botao "Equipar
        /// (40% do maximo)" da mochila e da aba Equip. No FIM do pacote, depois do sangue.
        /// </summary>
        public byte PesoPct;

        /// <summary>
        /// (v0.3.0) O KAIO-KEN NA FICHA: a maestria (`Fighter.KaiokenMastery`, com o piso de quem destrava a tecnica), o
        /// ultimo multiplicador aceso (`Fighter.KaiokenVezes`; zero = nunca) e se ele esta ACESO agora. A aba Forms escreve
        /// "dominado ate xN" e a tela de escolha (`Client/TelaDeKaioken`) parte do ultimo. No FIM do pacote, depois dos pesos.
        /// </summary>
        public float KaiokenMaestria;
        public byte KaiokenVezes;
        public bool KaiokenAceso;

        /// <summary>
        /// (2026-10-17) AS SKILLS DOS KITS DE RACA, uma por bit (`Core.Races.SkillRacial`): <see cref="SkillsRaciais"/> sao as que valem neste
        /// corpo -- o kit inteiro da raca, ou as que o BIO-ANDROIDE escolheu do sangue --, e <see cref="SkillsDoSangue"/> as que o sangue do
        /// bio da pra escolher (zero pra quem nao e bio). A aba Skills le as duas: os botoes das ativas e os da escolha do DNA. No FIM do
        /// pacote, depois do Kaio-ken.
        /// </summary>
        public uint SkillsRaciais, SkillsDoSangue;

        public readonly bool Tem(Poder p) => (Poderes & (uint)p) != 0;

        public readonly void Write(NetDataWriter w)
        {
            w.Put(PhysOff); w.Put(PhysDef); w.Put(KiOff); w.Put(KiDef);
            w.Put(Technique); w.Put(KiSkill); w.Put(Speed); w.Put(Esoteric);
            w.Put(Willpower); w.Put(Stamina);
            w.Put(Poderes);
            w.Put(Idade);
            w.Put(MesesDaIdade);
            w.Put((byte)Tamanho); w.Put((byte)TamanhoEscolhido);
            w.Put(Raca ?? "");
            w.Put(Classe ?? "");
            w.Put(FormaAtual);
            (ushort, float)[] ms = Maestrias ?? [];
            w.Put((byte)Math.Min(ms.Length, 255));
            for (int i = 0; i < ms.Length && i < 255; i++) { w.Put(ms[i].Item1); w.Put(ms[i].Item2); }
            w.Put(Disciplina); w.Put(DiscReal); w.Put(DiscAtual); w.Put(DiscLigada);
            w.Put(GanhoDeTreino); w.Put(Gravidade); w.Put(Aclimatacao);
            w.Put(PesoMult); w.Put(ZonaMult); w.Put(Esmagamento); w.Put(PesoKg);
            w.Put(SalaFase); w.Put(SalaMinutos);

            // AS PERICIAS VAO NO FIM, DEPOIS DE TUDO QUE JA EXISTIA: o layout antigo fica intacto e um
            // leitor que nao as conheca para exatamente onde parava. Sempre as dezenove, na ordem da
            // tabela `PericiasDeKi`; um vetor curto ou nulo sai como zeros pra que o leitor nunca dependa
            // do tamanho do que o escritor tinha em maos.
            float[] ps = Pericias ?? [];
            for (int i = 0; i < PericiasDeKi.Length; i++) w.Put(i < ps.Length ? ps[i] : 0f);
            w.Put(PesoVestido ?? "");
            w.Put(PesoDegrausDoCorpo);
            w.Put(Sangue ?? "");
            w.Put(PesoPct);
            w.Put(KaiokenMaestria); w.Put(KaiokenVezes); w.Put(KaiokenAceso);
            w.Put(SkillsRaciais); w.Put(SkillsDoSangue);
            w.Put(VigorMult);
            w.Put(Ascensao);
            w.Put(Karma); w.Put(TemReputacao); w.Put(Reputacao);
            w.Put(IdadeMult);
            w.Put(PesoAlvo); w.Put(PesoAlvoMax);   // (2026-12-11, o pedido 361)
        }

        public static AtributosState Read(NetDataReader r) => new()
        {
            PhysOff = r.GetFloat(), PhysDef = r.GetFloat(), KiOff = r.GetFloat(), KiDef = r.GetFloat(),
            Technique = r.GetFloat(), KiSkill = r.GetFloat(), Speed = r.GetFloat(), Esoteric = r.GetFloat(),
            Willpower = r.GetFloat(), Stamina = r.GetFloat(),
            Poderes = r.GetUInt(),
            Idade = r.GetInt(),
            MesesDaIdade = r.GetByte(),
            Tamanho = (Tamanho)r.GetByte(), TamanhoEscolhido = (Tamanho)r.GetByte(),
            Raca = r.GetString(24),
            Classe = r.GetString(24),
            FormaAtual = r.GetUShort(),
            Maestrias = LerMaestrias(r),
            Disciplina = r.GetByte(),
            DiscReal = r.GetFloat(),
            DiscAtual = r.GetFloat(),
            DiscLigada = r.GetBool(),
            GanhoDeTreino = r.GetFloat(),
            Gravidade = r.GetFloat(),
            Aclimatacao = r.GetFloat(),
            PesoMult = r.GetFloat(),
            ZonaMult = r.GetFloat(),
            Esmagamento = r.GetFloat(),
            PesoKg = r.GetFloat(),
            SalaFase = r.GetByte(),
            SalaMinutos = r.GetFloat(),
            Pericias = LerPericias(r),
            PesoVestido = r.GetString(80),
            PesoDegrausDoCorpo = r.GetByte(),
            Sangue = r.GetString(160),
            PesoPct = r.GetByte(),
            KaiokenMaestria = r.GetFloat(),
            KaiokenVezes = r.GetByte(),
            KaiokenAceso = r.GetBool(),
            SkillsRaciais = r.GetUInt(),
            SkillsDoSangue = r.GetUInt(),
            VigorMult = r.GetFloat(),
            Ascensao = r.GetFloat(),
            Karma = r.GetShort(),
            TemReputacao = r.GetBool(),
            Reputacao = r.GetFloat(),
            IdadeMult = r.GetFloat(),
            PesoAlvo = r.GetByte(),   // (2026-12-11, o pedido 361)
            PesoAlvoMax = r.GetByte(),
        };

        private static (ushort, float)[] LerMaestrias(NetDataReader r)
        {
            int n = r.GetByte();
            var v = new (ushort, float)[n];
            for (int i = 0; i < n; i++) v[i] = (r.GetUShort(), r.GetFloat());
            return v;
        }

        /// <summary>As dezenove, na ordem da tabela -- o par exato do laco do <see cref="Write"/>.</summary>
        private static float[] LerPericias(NetDataReader r)
        {
            var v = new float[PericiasDeKi.Length];
            for (int i = 0; i < v.Length; i++) v[i] = r.GetFloat();
            return v;
        }
    }

    /// <summary>Quantos caracteres uma fala pode ter. O BYOND cortava em 1000; aqui tambem.</summary>
    public const int MaxFala = 1000;

    /// <summary>
    /// O TETO DE UM NOME DE CORPO NO FIO: o nome do `S2C.PeerLook` e o autor do `S2C.Chat`. Quem le pergunta com ele, e
    /// quem escreve corta nele (<see cref="NomeNoFio"/>) -- o `GetString(max)` do LiteNetLib NAO corta: acima do teto ele
    /// devolve string VAZIA.
    ///
    /// ============================ (2026-10-19) POR QUE NAO E O 24 DA CRIACAO ============================
    /// A criacao limita o nome a 24 letras, e o cliente lia o `PeerLook` com 24 e o autor do chat com 32. Mas o servidor
    /// batiza corpos DERIVADOS de um nome, e eles passam disso: "Bio-Androide de X" (+16, e e o nome que fica no save),
    /// "corpo de X" (+9), "X Android Body Model-#N" (+25, o droide do Super Computador), "X Simulation" (+11), "imagem de
    /// X" (+10), "X (mente)" (+8), "X Copy" (+5) -- e um se poe sobre o outro: o corpo do droide de um Bio-Androide tem 74
    /// letras. Nem precisa de jogador: o "corpo de Soldado do Freeza" da tropa de saga tem 26. Com o nome vazio o rotulo do
    /// alvo virava "#id", a aba People "desconhecido #id" (e nao guardava a foto), o radio do scouter dizia "alguem", a fala
    /// da cinematica alheia nem entrava no chat, e acima de 32 a linha do chat saia sem autor.
    ///
    /// 96 cobre todo derivado de um degrau e o Bio-Androide de um Bio-Androide (90); o corte do escritor garante que uma
    /// cadeia mais funda chega como o COMECO do nome, e nunca vazia. Cortar no 24 do lado de quem escreve seria pior que o
    /// vazio pra metade deles: o derivado poe o prefixo na frente, e "corpo de Bio-Androide de" nao diz de quem.
    /// ==================================================================================================
    /// </summary>
    public const int MaxNomeNoFio = 96;

    /// <summary>(2026-12-23, o pedido 482) O tamanho do corpo viaja nos bits 2 e 3 do byte da fusao do `S2C.PeerLook`; o tipo dela usa os dois de baixo.</summary>
    public const int BitDoTamanhoNoLook = 2;

    /// <summary>
    /// DEFEITO INJETADO (bancada `--diagbalao`, "O NOME COMPRIDO NO FIO"): o servidor volta a escrever o nome sem o corte
    /// do <see cref="NomeNoFio"/>, e o nome acima do teto chega VAZIO. Falso em jogo, sempre.
    /// </summary>
    public static bool NomeSemCorteDeTeste;

    /// <summary>
    /// O NOME COMO ELE VIAJA: inteiro ate o <see cref="MaxNomeNoFio"/>, cortado nele acima disso -- sem partir um par
    /// substituto no meio (meio caractere e texto que o outro lado nao decodifica; e o `Cortar` do `FioDoMenuDoDragao`).
    /// Quem escreve nome de corpo no fio passa por aqui: o `PacoteDeAparencia` e o `Mandar` do servidor.
    /// </summary>
    public static string NomeNoFio(string? nome)
    {
        if (string.IsNullOrEmpty(nome)) return "";
        if (NomeSemCorteDeTeste || nome.Length <= MaxNomeNoFio) return nome;
        return char.IsHighSurrogate(nome[MaxNomeNoFio - 1]) ? nome[..(MaxNomeNoFio - 1)] : nome[..MaxNomeNoFio];
    }

    /// <summary>Um membro, do jeito que o boneco de dano precisa ver.</summary>
    public struct ParteState
    {
        public string Nome;
        public byte Vida;       // 0-100
        public bool Decepado;
        public bool Perdido;    // (2026-12-18, o pedido 438) Sem regeneracao, mesmo enquanto a ferida esta aberta.
    }

    /// <summary>
    /// O CORPO EM PARTES, do dono pro dono. Nao vai no snapshot e nao vai pra mais ninguem:
    /// saber que o inimigo esta com o braco direito a 12% e informacao de ficha.
    ///
    /// So sai quando algo MUDA -- o servidor compara uma assinatura, exatamente como o
    /// original fazia (`last_sig` do LimbHPIndicator), porque redesenhar 15 overlays tres
    /// vezes por segundo sem nada ter mudado e trabalho jogado fora nas duas pontas.
    ///
    /// Manda o NOME de cada parte em vez de confiar na ordem: um Saiyajin tem 15 partes e um
    /// humano 14, e um dia alguma raca tera outra coisa. Indice posicional aqui seria um bug
    /// esperando o primeiro membro novo.
    /// </summary>
    public static void PutCorpo(this NetDataWriter w, IReadOnlyList<ParteState> partes)
    {
        w.Put((byte)Math.Min(partes.Count, 255));
        for (int i = 0; i < partes.Count && i < 255; i++)
        {
            w.Put(partes[i].Nome);
            // (2026-12-18, o pedido 438) 255 se volta, 254 se perdeu de vez. Mesmo byte, so no pacote do dono.
            w.Put((byte)(partes[i].Decepado ? (partes[i].Perdido ? 254 : 255) : partes[i].Vida));
        }
    }

    public static List<ParteState> GetCorpo(this NetDataReader r)
    {
        int n = r.GetByte();
        var l = new List<ParteState>(n);
        for (int i = 0; i < n; i++)
        {
            string nome = r.GetString(32);
            byte v = r.GetByte();
            l.Add(new ParteState { Nome = nome, Vida = v >= 254 ? (byte)0 : v, Decepado = v >= 254, Perdido = v == 254 });
        }
        return l;
    }

    // =====================================================================
    // (2026-12-20, o pedido 476) O visor do scouter e separado do Sense. A posicao em pixels tambem vale no espaco,
    // onde os eixos podem ser negativos e o snapshot comum so traz os corpos dos setores proximos.
    public readonly record struct LeituraScouter(int Corpo, Vec2 Pos, double Bp);

    // 16 bytes por corpo. O BP ja vem arredondado. Cabe inteiro ate o teto de 100 milhoes e -1 significa "???".
    public static void PutVisorScouter(this NetDataWriter w, uint geracao, ulong zona, IReadOnlyList<LeituraScouter> lista)
    {
        w.Put(geracao);
        w.Put(zona);
        w.Put(lista.Count);
        foreach (LeituraScouter p in lista)
        {
            w.Put(p.Corpo);
            w.PutVec(p.Pos);
            w.Put(double.IsNaN(p.Bp) ? -1 : (int)p.Bp);
        }
    }

    public static (uint Geracao, ulong Zona, List<LeituraScouter> Lista) GetVisorScouter(this NetDataReader r)
    {
        uint geracao = r.GetUInt();
        ulong zona = r.GetULong();
        int n = r.GetInt();
        if (n < 0 || 16L * n != r.AvailableBytes) throw new System.IO.InvalidDataException("Tamanho incorreto da lista do visor.");
        var lista = new List<LeituraScouter>(n);
        for (int i = 0; i < n; i++)
        {
            int corpo = r.GetInt();
            Vec2 pos = r.GetVec();
            int bp = r.GetInt();
            lista.Add(new LeituraScouter(corpo, pos, bp < 0 ? double.NaN : bp));
        }
        return (geracao, zona, lista);
    }

    /// <summary>Uma presenca na aba Sense. As marcas de ausencia no fio continuam as mesmas.</summary>
    public struct PresencaState
    {
        /// <summary>O nome -- so de quem eu CONHECO (contato do convivio). Vazio = "??? (assinatura)".</summary>
        public string Nome;
        /// <summary>A assinatura de quem eu NAO conheco (a que o `HtmlUI.dm:374` escreve entre parenteses); vazia quando o nome vai, ou quando o corpo nao tem identidade (NPC).</summary>
        public string Assinatura;
        /// <summary>O primeiro nivel da skill capaz de sentir este corpo.</summary>
        public byte Alcance;
        /// <summary>O poder em % do MEU (`expressedBP alheio / max(meu, 1)`, arredondado para inteiro).</summary>
        public float PoderRelativo;
        /// <summary>Reservado. No Sense o poder absoluto vai sempre como NaN.</summary>
        public double Bp;
        /// <summary>A distancia em tiles, o `get_dist` do DM. <see cref="DistanciaDesconhecida"/> na galaxia.</summary>
        public ushort Distancia;
        /// <summary>O rumo em oito pontos, o `sense_dir_word` do DM -- indice em <see cref="NomesDosRumos"/> (0 = "?").</summary>
        public byte Rumo;
        /// <summary>Coordenadas reservadas. No Sense vao como -1.</summary>
        public short X, Y;
        /// <summary>Onde esta -- so na galaxia (o `z[D.z]` do DM virou o nome do lugar). Vazia nas outras.</summary>
        public string Zona;
        /// <summary>E um chefe NPC.</summary>
        public bool Chefe;

        /// <summary>
        /// O id do corpo no servidor. O nome nao distingue homonimos (o jogo esta cheio deles); o botao do
        /// Instant Transmission mira por aqui. 0 = o pacote nao apontou um corpo.
        /// </summary>
        public int Corpo;

        public readonly void Write(NetDataWriter w)
        {
            w.Put(Nome ?? ""); w.Put(Assinatura ?? "");
            w.Put(Alcance); w.Put(PoderRelativo); w.Put(Bp);
            w.Put(Distancia); w.Put(Rumo); w.Put(X); w.Put(Y);
            w.Put(Zona ?? ""); w.Put(Chefe); w.Put(Corpo);
        }

        public static PresencaState Read(NetDataReader r) => new()
        {
            Nome = r.GetString(64), Assinatura = r.GetString(16),
            Alcance = r.GetByte(), PoderRelativo = r.GetFloat(), Bp = r.GetDouble(),
            Distancia = r.GetUShort(), Rumo = r.GetByte(), X = r.GetShort(), Y = r.GetShort(),
            Zona = r.GetString(64), Chefe = r.GetBool(), Corpo = r.GetInt(),
        };
    }

    /// <summary>As oito palavras do `sense_dir_word` (`HtmlUI.dm:321-331`), pelo indice de <see cref="PresencaState.Rumo"/>. As letras sao as do DM (N, NE, E, SE, S, SW, W, NW).</summary>
    public static readonly string[] NomesDosRumos = ["?", "N", "NE", "E", "SE", "S", "SW", "W", "NW"];

    public static string NomeDoRumo(byte rumo) => rumo < NomesDosRumos.Length ? NomesDosRumos[rumo] : "?";


    /// <summary>A marca de "distancia nao informada" em <see cref="PresencaState.Distancia"/> (a galaxia so diz o lugar).</summary>
    public const ushort DistanciaDesconhecida = ushort.MaxValue;

    /// <param name="nivel">(2026-10-18) o NIVEL DO SENSE de quem le (`SenseEmNiveis`) -- a aba diz o alcance que ele tem.</param>
    public static void PutSentidos(this NetDataWriter w, byte nivel, IReadOnlyList<PresencaState> lista)
    {
        w.Put(false);   // bit reservado do antigo Scan
        w.Put(nivel);
        w.Put((byte)Math.Min(lista.Count, 255));
        for (int i = 0; i < lista.Count && i < 255; i++) lista[i].Write(w);
    }

    public static (bool Scan, byte Nivel, List<PresencaState> Lista) GetSentidos(this NetDataReader r)
    {
        bool scan = r.GetBool();
        byte nivel = r.GetByte();
        int n = r.GetByte();
        var l = new List<PresencaState>(n);
        for (int i = 0; i < n; i++) l.Add(PresencaState.Read(r));
        return (scan, nivel, l);
    }

    /// <summary>
    /// O relato de um golpe, do jeito que a rede carrega.
    ///
    /// O DANO SO VAI PROS DOIS ENVOLVIDOS. Quem so esta assistindo recebe o evento sem numero
    /// -- ve o impacto, ouve o som, mas nao le a ficha alheia. Isso e a mesma regra do BP
    /// invisivel: informacao de poder nao viaja de graca so porque alguem estava por perto.
    /// </summary>
    public struct HitEvent
    {
        public int Atacante, Alvo;
        public byte Desfecho;

        /// <summary>
        /// Peso do baque: 1 pequeno, 2 medio, 3 grande. Quem escolhe e o SERVIDOR (e ele
        /// quem conhece o combo), pra os dois lados ouvirem o MESMO impacto.
        /// </summary>
        public byte Nivel;

        /// <summary>(2026-12-22, o pedido 481) Qual dos quatro golpes desenhados foi este. Ver <see cref="ProximoGolpe"/>.</summary>
        public byte Golpe;
        public bool TemDano;
        public float Dano;
        public string Membro;

        /// <summary>
        /// DE ONDE O SOCO SAIU -- a posicao do atacante NO INSTANTE em que o servidor resolveu.
        ///
        /// ============================ POR QUE ELA PRECISA VIAJAR ============================
        /// O arranque do soco (`Aproximar`) e um TELEPORTE de servidor de ate 128 px, e ele
        /// acontece no mesmo tratador de pacote que anuncia o golpe. A posicao nova so alcanca
        /// quem assiste no snapshot do PROXIMO tique (ate 33 ms depois) -- e mesmo la o corpo
        /// remoto nao salta, ele INTERPOLA por mais um intervalo.
        ///
        /// Sem esta coordenada o cliente desenhava a faisca no meio das posicoes DESENHADAS: o
        /// atacante ainda no ponto de partida, a vitima no lugar dela, e o baque estourando no
        /// chao vazio entre os dois. O dono fotografou isso e leu como o que parecia ser:
        /// "percebi q as vezes a hitbox pega MUITO longe". A hitbox nunca passou de 40 px -- o
        /// DESENHO e que estava atrasado.
        ///
        /// E o mesmo remedio que este projeto ja aplicou pro vulto do Zanzoken, que nascia no
        /// lugar errado pela mesma razao (ver `S2C.Zanzo` e `World.AoPiscar`). A faisca tinha
        /// ficado de fora daquele conserto.
        ///
        /// SO VIAJA QUANDO HA ALVO: soco no ar nao desenha faisca, entao nao paga os 8 bytes.
        /// </summary>
        public Vec2 PosAtacante;
        public bool Quebrou, Decepou, Nocauteou, Morreu, Rabo;

        /// <summary>
        /// ONDE O IMPACTO ACONTECEU -- so quando ele NAO e entre os dois corpos: o tiro. Ver <see cref="Ponto"/>.
        ///
        /// Mora no BIT 32 do byte de desfechos, que estava livre desde que o `Zanzo` saiu dele (o vulto
        /// passou a viajar pelo `S2C.Zanzo`, com a posicao de onde o corpo saiu).
        /// </summary>
        public bool TemPonto;

        /// <summary>
        /// O PONTO DO IMPACTO, RELATIVO A QUEM APANHOU -- em pixel de mundo, a partir do centro do corpo dele no
        /// instante do golpe. Vale quando <see cref="TemPonto"/>.
        ///
        /// RELATIVO, E NAO ABSOLUTO, de proposito: o corpo de quem apanha e desenhado no PASSADO (a linha do
        /// tempo do `RemotePlayer`, ~100 ms) e subido pela altura do voo. Um ponto absoluto estouraria a faisca
        /// onde o corpo ESTA no servidor, e um corpo levado pelo feixe ja esta 30 px adiante do desenho dele.
        /// Somado ao corpo DESENHADO, o ponto fica colado nele -- na beirada, na altura, no instante certo.
        ///
        /// ============================ POR QUE O MEIO DOS DOIS CORPOS NAO SERVE PRA TIRO ============================
        /// O cliente estoura a faisca no MEIO do atacante e da vitima, e pra um soco isso esta certo: o punho
        /// e o corpo estao a menos de um tile. Pra um raio de vinte tiles, o meio e o meio do RAIO -- e a foto
        /// do dono de 2026-09-23 e exatamente isso: *"o efeito de hit tem q ser na cabeca do beam e nao no
        /// meio dele"*. Quem sabe onde a cabeca encostou e o servidor (`Feixe.PontoDoImpacto`), e ele manda.
        /// ============================================================================================
        /// </summary>
        public Vec2 Ponto;

        /// <summary>
        /// ONDE A FAISCA DESTE GOLPE ESTOURA, dadas as posicoes (desenhadas) dos dois corpos: o ponto do
        /// impacto quando ele veio, o meio dos dois quando nao. PURA e aqui, e nao no cliente, porque a
        /// bancada decodifica os bytes do fio e pergunta a MESMA coisa que o desenho pergunta.
        /// </summary>
        public Vec2 OndeEstoura(Vec2 atacante, Vec2 vitima) => TemPonto ? vitima + Ponto : (atacante + vitima) * 0.5f;

    /// <summary>
    /// HOUVE INVESTIDA -- o corpo REALMENTE fechou a distancia.
    ///
    /// Separado do <see cref="Zanzo"/> porque sao coisas diferentes: investir e do golpe pesado
    /// com alguem no alcance; a miragem exige a SKILL por cima disso. O dono relatou o sintoma de
    /// os dois nao existirem: "ao ficar parado e bater segurando o shift ele faz o som de corrida"
    /// -- o cliente tocava o rasgo na tecla, sem saber se houve arranque.
    ///
    /// Cabe no bit 64 do mesmo byte de desfechos. Ainda sobra um.
    /// </summary>
    public bool Investiu;

    /// <summary>
    /// QUEM ESQUIVOU tem a Afterimage -- e por isso deixa vulto no lugar.
    ///
    /// PRECISA SER UM BIT PROPRIO: o <see cref="Zanzo"/> fala da skill do ATACANTE (a miragem da
    /// investida). Reusar aquele desenharia o vulto da esquiva com base na skill da pessoa errada
    /// -- quem apanhou apareceria piscando porque quem BATEU sabe Zanzoken.
    ///
    /// E o ultimo bit livre do byte de desfechos (128).
    /// </summary>
    public bool ZanzoEsquiva;

        public void Write(NetDataWriter w)
        {
            w.Put(Atacante); w.Put(Alvo); w.Put(Desfecho); w.Put((byte)((Nivel & 15) | ((Golpe & 3) << 4)));
            if (Alvo != 0) w.PutVec(PosAtacante);   // ver `PosAtacante`
            w.Put(TemDano);
            if (TemDano) { w.Put(Dano); w.Put(Membro ?? ""); }
            w.Put((byte)((Quebrou ? 1 : 0) | (Decepou ? 2 : 0) | (Nocauteou ? 4 : 0)
                       | (Morreu ? 8 : 0) | (Rabo ? 16 : 0) | (TemPonto ? 32 : 0) | (Investiu ? 64 : 0)
                       | (ZanzoEsquiva ? 128 : 0)));
            if (TemPonto) w.PutVec(Ponto);   // DEPOIS do byte de desfechos: e ele que diz se o ponto vem
        }

        public static HitEvent Read(NetDataReader r)
        {
            var h = new HitEvent
            {
                Atacante = r.GetInt(), Alvo = r.GetInt(), Desfecho = r.GetByte(),
                Nivel = r.GetByte(), Membro = "",
            };
            h.Golpe = (byte)((h.Nivel >> 4) & 3);
            h.Nivel &= 15;
            if (h.Alvo != 0) h.PosAtacante = r.GetVec();
            h.TemDano = r.GetBool();
            if (h.TemDano) { h.Dano = r.GetFloat(); h.Membro = r.GetString(32); }
            byte f = r.GetByte();
            h.Quebrou = (f & 1) != 0; h.Decepou = (f & 2) != 0;
            h.Nocauteou = (f & 4) != 0; h.Morreu = (f & 8) != 0; h.Rabo = (f & 16) != 0;
            h.TemPonto = (f & 32) != 0;
            h.Investiu = (f & 64) != 0;
            h.ZanzoEsquiva = (f & 128) != 0;
            if (h.TemPonto) h.Ponto = r.GetVec();
            return h;
        }
    }

    // ---------------------------------------------------------------------
    // helpers de leitura/escrita dos tipos do Core
    // ---------------------------------------------------------------------
    public static void PutVec(this NetDataWriter w, Vec2 v) { w.Put(v.X); w.Put(v.Y); }
    public static Vec2 GetVec(this NetDataReader r) => new(r.GetFloat(), r.GetFloat());

    public static void PutZone(this NetDataWriter w, ZoneKey z)
    {
        w.Put(z.Kind);
        w.Put(z.Name);
        w.Put(z.Seed);
    }

    public static ZoneKey GetZone(this NetDataReader r)
    {
        byte kind = r.GetByte();
        string name = r.GetString();
        ulong seed = r.GetULong();
        return new ZoneKey(kind, name, seed);
    }

    /// <summary>A ficha da criacao. O servidor NAO confia nela pra stat: so pros dados de
    /// identidade (nome/raca/genero/idade) e pra linhagem NAS 3 racas em que ela e escolhida.</summary>
    public static void PutDraft(this NetDataWriter w, CharacterDraft d)
    {
        w.Put(d.Name); w.Put(d.Race); w.Put(d.Planet);
        w.Put(d.Gender); w.Put(d.Age); w.Put(d.ChosenClass);
        // O PORTE MEXE EM STAT, entao o servidor precisa dele -- e vai validar contra a lista.
        w.Put(d.Porte);
        w.Put(d.Backstory);
        // O PEDIDO DE BERCO. Um bit, e nao um planeta: ver `CharacterDraft.PertoDeCasa`.
        w.Put(d.PertoDeCasa);
        // (2026-10-17) O BEBE DE QUEM ELE NASCE (0 = criacao comum). Ver `CharacterDraft.FilhoDe`.
        w.Put(d.FilhoDe);
    }

    public static CharacterDraft GetDraft(this NetDataReader r) => new()
    {
        Name = r.GetString(24), Race = r.GetString(24), Planet = r.GetString(24),
        Gender = r.GetString(8), Age = r.GetInt(), ChosenClass = r.GetString(32),
        Porte = r.GetString(16),
        // O TETO DA LEITURA E MAIOR QUE O DA REGRA de proposito. `GetString(max)` do LiteNetLib
        // nao trunca: acima do teto ele consome os bytes e devolve VAZIO. Cortar em 500 aqui faria
        // uma historia de 501 caracteres chegar como historia vazia, e o jogador leria "escreva a
        // historia" depois de ter escrito demais. Lendo com folga, quem recusa e o `Validar`, que
        // sabe dizer o motivo certo.
        Backstory = r.GetString(CharacterDraft.BackstoryMax * 2),
        PertoDeCasa = r.GetBool(),
        FilhoDe = r.GetInt(),
    };

    /// <summary>
    /// (2026-10-17) O BEBE A CAMINHO que a criacao oferece, no fim do `S2C.SlotList`: um byte de presenca e, se houver, os pais, a
    /// raca, as linhagens que o filho pode ter e se e um OVO (um pai so, no lugar da mae). Ver `GameServer.Filhos.cs`.
    /// </summary>
    public static void PutOfertaDeBebe(this NetDataWriter w, OfertaDeBebe? b)
    {
        w.Put(b != null);
        if (b == null) return;
        w.Put(b.Id); w.Put(b.Pai); w.Put(b.Mae); w.Put(b.Raca);
        w.Put((byte)Math.Min(b.Linhagens.Length, 8));
        for (int i = 0; i < Math.Min(b.Linhagens.Length, 8); i++) w.Put(b.Linhagens[i]);
        w.Put(b.DeOvo);
    }

    public static OfertaDeBebe? GetOfertaDeBebe(this NetDataReader r)
    {
        if (r.AvailableBytes < 1 || !r.GetBool()) return null;
        int id = r.GetInt();
        string pai = r.GetString(24), mae = r.GetString(24), raca = r.GetString(24);
        var linhagens = new string[Math.Min((int)r.GetByte(), 8)];
        for (int i = 0; i < linhagens.Length; i++) linhagens[i] = r.GetString(32);
        return new OfertaDeBebe(id, pai, mae, raca, linhagens, r.GetBool());
    }

    // (2026-12-18, o pedido 430) Estas constantes entram na digital do protocolo. A aparencia anterior nao trazia o byte das tintas.
    private const byte PrimariaJanemba = 1, SecundariaJanemba = 2;
    // (2026-12-18, o pedido 448) Os dois bits baixos continuam sendo do Janemba. A constante muda a digital do protocolo.
    private const int DeslocamentoBio448 = 2;

    // (2026-12-20, o pedido 466) O bit alto entra na digital da rede. As contagens antigas de zero a sete continuam validas.
    private const byte ComTintasFrost466 = 0x80;
    // (2026-12-22, o pedido 481) As familias do corpo novo (`PaletaCorpo481`), no bit ao lado. Sem escolha o pacote e o vistos.dat nao mudam.
    private const byte ComCoresDoCorpo481 = 0x40;

    private static byte MascaraCorpo481(Appearance a)
    {
        int bits = 0;
        for (int casa = 1; casa < PaletaCorpo481.Casas; casa++)
            if (a.CorDoCorpo481(casa).HasValue) bits |= 1 << casa;
        return (byte)bits;
    }

    private static void PutCoresDoCorpo481(NetDataWriter w, Appearance a, byte presentes)
    {
        w.Put(presentes);
        for (int casa = 1; casa < PaletaCorpo481.Casas; casa++)
            if ((presentes & (1 << casa)) != 0 && a.CorDoCorpo481(casa) is { } cor) { w.Put(cor.R); w.Put(cor.G); w.Put(cor.B); }
    }

    private static bool GetCoresDoCorpo481(NetDataReader r, Appearance a)
    {
        if (r.AvailableBytes < 1) return false;
        int presentes = r.GetByte();
        // a casa 0 e a pele, que viaja no campo dela
        if (presentes == 0 || (presentes & 1) != 0 || r.AvailableBytes < 3 * System.Numerics.BitOperations.PopCount((uint)presentes)) return false;
        for (int casa = 1; casa < PaletaCorpo481.Casas; casa++)
            if ((presentes & (1 << casa)) != 0) a.PintarCorpo481(casa, new Rgb(r.GetByte(), r.GetByte(), r.GetByte()));
        return true;
    }

    /// <summary>
    /// (2026-12-22, o pedido 481) O verbo das cores do corpo: a folha que o painel viu e as oito casas, "-" onde fica a cor original. No maximo
    /// 3 + 8 * 7 letras.
    /// </summary>
    public static string CoresDoCorpo481(Appearance a, PaletaCorpo481.Folha481 folha) =>
        folha.Id + "|" + string.Join(',', Enumerable.Range(0, PaletaCorpo481.Casas)
            .Select(c => folha.Pinta(c) && a.CorDoCorpo481(c) is { } cor ? $"{cor.R:X2}{cor.G:X2}{cor.B:X2}" : "-"));

    /// <summary>As oito cores do verbo, ou nulo quando ele nao e desta folha, pede familia que ela nao tem ou veio torto.</summary>
    public static Rgb?[]? LerCoresDoCorpo481(string arg, PaletaCorpo481.Folha481 folha)
    {
        string prefixo = folha.Id + "|";
        if (arg.Length > MaxArgDeVerbo || !arg.StartsWith(prefixo, StringComparison.Ordinal)) return null;
        string[] partes = arg[prefixo.Length..].Split(',');
        if (partes.Length != PaletaCorpo481.Casas) return null;
        var cores = new Rgb?[PaletaCorpo481.Casas];
        for (int c = 0; c < partes.Length; c++)
        {
            if (partes[c] == "-") continue;
            if (!folha.Pinta(c) || partes[c].Length != 6
                || !int.TryParse(partes[c], System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture,
                	out int rgb)) return null;
            cores[c] = new Rgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        }
        return cores;
    }

    private static byte MascaraFrost466(Appearance a, Span<byte> canais)
    {
        if (!a.TemTintasFrost466() || a.FormasDeFrost.Count is not (3 or 7)) return 0;
        int presentes = 0;
        for (int slot = 0; slot < a.FormasDeFrost.Count; slot++)
        {
            int bits = 0;
            for (int c = 0; c < 8; c++)
                if (a.CorFrost466(slot, c).HasValue) bits |= 1 << c;
            canais[slot] = (byte)bits;
            if (bits != 0) presentes |= 1 << slot;
        }
        return (byte)presentes;
    }

    private static void PutTintasFrost466(NetDataWriter w, Appearance a, byte presentes, ReadOnlySpan<byte> canais)
    {
        w.Put(presentes);
        for (int slot = 0; presentes != 0; slot++, presentes >>= 1)
        {
            if ((presentes & 1) == 0) continue;
            w.Put(canais[slot]);
            for (int c = 0, bits = canais[slot]; bits != 0; c++, bits >>= 1)
                if ((bits & 1) != 0 && a.CorFrost466(slot, c) is { } cor)
                {
                    w.Put(cor.R);
                    w.Put(cor.G);
                    w.Put(cor.B);
                }
        }
    }

    private static bool GetTintasFrost466(NetDataReader r, Appearance a, bool permiteLimpar)
    {
        int n = a.FormasDeFrost.Count;
        if (n is not (3 or 7) || r.AvailableBytes < 1) return false;
        int presentes = r.GetByte();
        if (presentes == 0) return permiteLimpar;
        if ((presentes >> n) != 0) return false;
        for (int slot = 0; presentes != 0; slot++, presentes >>= 1)
        {
            if ((presentes & 1) == 0) continue;
            if (r.AvailableBytes < 1) return false;
            int bits = r.GetByte();
            int canais = Jandirus.Core.Races.PaletaFrost466.Canais(a.FormasDeFrost[slot]);
            if (bits == 0 || (bits >> canais) != 0) return false;
            for (int c = 0; bits != 0; c++, bits >>= 1)
            {
                if ((bits & 1) == 0) continue;
                if (r.AvailableBytes < 3) return false;
                a.PintarFrost466(slot, c, new Rgb(r.GetByte(), r.GetByte(), r.GetByte()));
            }
        }
        return true;
    }

    // (2026-12-20, o pedido 466) O verbo identifica o desenho de cada posicao para recusar uma previa desatualizada.
    // (2026-12-20, o pedido 466) No maximo 1 + 7 + 1 + 7 + 56 * 3 = 184 bytes, ou 248 caracteres Base64.
    public static string PaletaFrost466(Appearance a)
    {
        if (a.FormasDeFrost.Count is not (3 or 7)) return "";
        var w = new NetDataWriter();
        w.Put((byte)a.FormasDeFrost.Count);
        foreach (string nome in a.FormasDeFrost)
        {
            int indice = Array.IndexOf(FormasDeFrost.Catalogo, nome);
            if (indice < 0) return "";
            w.Put((byte)indice);
        }
        Span<byte> canais = stackalloc byte[FormasDeFrost.Total];
        byte presentes = MascaraFrost466(a, canais);
        PutTintasFrost466(w, a, presentes, canais);
        return Convert.ToBase64String(w.CopyData());
    }

    public static Appearance? LerPaletaFrost466(string arg, Appearance atual)
    {
        if (arg.Length == 0 || arg.Length > MaxArgDeVerbo) return null;
        Span<byte> dados = stackalloc byte[MaxArgDeVerbo];
        if (!Convert.TryFromBase64String(arg, dados, out int n) || n < 2 || Convert.ToBase64String(dados[..n]) != arg) return null;
        int quantos = dados[0];
        if (quantos is not (3 or 7) || quantos != atual.FormasDeFrost.Count || n < quantos + 2) return null;
        for (int i = 0; i < quantos; i++)
        {
            int indice = dados[i + 1];
            if (indice >= FormasDeFrost.Catalogo.Length || FormasDeFrost.Catalogo[indice] != atual.FormasDeFrost[i]) return null;
        }
        var r = new NetDataReader(dados[(quantos + 1)..n].ToArray());
        var a = new Appearance { FormasDeFrost = [.. atual.FormasDeFrost] };
        return GetTintasFrost466(r, a, true) && r.AvailableBytes == 0 ? a : null;
    }

    private static void PutPaleta448(NetDataWriter w, Appearance a, bool soBio)
    {
        int presentes = soBio ? 0 : ((a.CorJanemba.HasValue ? PrimariaJanemba : 0) | (a.CorJanemba2.HasValue ? SecundariaJanemba : 0));
        Span<byte> mascara = stackalloc byte[Appearance.FormasBio448];
        if (a.TemTintasBio448())
            for (int forma = 0; forma < mascara.Length; forma++)
            {
                int m = 0;
                for (int canal = 0; canal < Appearance.CanaisBio448(forma); canal++)
                    if (a.CorBio448(forma, canal).HasValue) m |= 1 << canal;
                mascara[forma] = (byte)m;
                if (m != 0) presentes |= 1 << (DeslocamentoBio448 + forma);
            }

        w.Put((byte)presentes);
        if (!soBio && a.CorJanemba is { } primaria) { w.Put(primaria.R); w.Put(primaria.G); w.Put(primaria.B); }
        if (!soBio && a.CorJanemba2 is { } secundaria) { w.Put(secundaria.R); w.Put(secundaria.G); w.Put(secundaria.B); }
        if ((presentes >> DeslocamentoBio448) == 0) return;
        for (int forma = 0; forma < mascara.Length; forma++)
        {
            if (mascara[forma] == 0) continue;
            w.Put(mascara[forma]);
            for (int canal = 0; canal < Appearance.CanaisBio448(forma); canal++)
                if (a.CorBio448(forma, canal) is { } c) { w.Put(c.R); w.Put(c.G); w.Put(c.B); }
        }
    }

    private static bool GetPaleta448(NetDataReader r, Appearance a, bool soBio)
    {
        if (r.AvailableBytes < 1) return false;
        int presentes = r.GetByte();
        if (soBio && (presentes & (PrimariaJanemba | SecundariaJanemba)) != 0) return false;
        if (r.AvailableBytes < 3 * System.Numerics.BitOperations.PopCount((uint)(presentes & (PrimariaJanemba | SecundariaJanemba)))) return false;
        if ((presentes & PrimariaJanemba) != 0) a.CorJanemba = new Rgb(r.GetByte(), r.GetByte(), r.GetByte());
        if ((presentes & SecundariaJanemba) != 0) a.CorJanemba2 = new Rgb(r.GetByte(), r.GetByte(), r.GetByte());
        for (int forma = 0, bits = presentes >> DeslocamentoBio448; bits != 0; forma++, bits >>= 1)
        {
            if ((bits & 1) == 0) continue;
            if (r.AvailableBytes < 1) return false;
            int canais = r.GetByte();
            if (canais == 0 || (canais >> Appearance.CanaisBio448(forma)) != 0) return false;
            for (int canal = 0; canais != 0; canal++, canais >>= 1)
            {
                if ((canais & 1) == 0) continue;
                if (r.AvailableBytes < 3) return false;
                a.PintarBio448(forma, canal, new Rgb(r.GetByte(), r.GetByte(), r.GetByte()));
            }
        }
        return true;
    }

    // (2026-12-18, o pedido 448) O verbo leva so as tintas: com os 39 canais ocupados sao 124 bytes (168 em Base64).
    public static string PaletaBio448(Appearance a)
    {
        var w = new NetDataWriter();
        PutPaleta448(w, a, true);
        return Convert.ToBase64String(w.CopyData());
    }

    public static Appearance? LerPaletaBio448(string arg)
    {
        if (arg.Length == 0 || arg.Length > MaxArgDeVerbo) return null;
        Span<byte> dados = stackalloc byte[MaxArgDeVerbo];
        if (!Convert.TryFromBase64String(arg, dados, out int n) || Convert.ToBase64String(dados[..n]) != arg) return null;
        var r = new NetDataReader(dados[..n].ToArray());
        var a = new Appearance();
        return GetPaleta448(r, a, true) && r.AvailableBytes == 0 ? a : null;
    }

    /// <summary>Cor OPCIONAL: um byte de presenca antes. Ausente = a cor natural do sprite.</summary>
    public static void PutRgb(this NetDataWriter w, Rgb? c)
    {
        w.Put(c.HasValue);
        w.Put(c?.R ?? 0); w.Put(c?.G ?? 0); w.Put(c?.B ?? 0);
    }

    public static Rgb? GetRgb(this NetDataReader r)
    {
        bool tem = r.GetBool();
        var c = new Rgb(r.GetByte(), r.GetByte(), r.GetByte());
        return tem ? c : null;
    }

    // (2026-12-20, o pedido 470) O bit alto so aparece com familias. Sem ele, o pacote fica igual,
    // inclusive para os retratos que o cliente ja tem no disco. Um bit por familia, tres bytes por cor.
    private const byte ComFamilias470 = 0x80;
    public const int MaxIdDaPilha470 = 128;

    private static void PutRoupa470(NetDataWriter w, IReadOnlyList<PecaDeRoupa> roupa)
    {
        int n = Math.Min(roupa.Count, Appearance.MaxRoupa);
        bool pintada = false;
        for (int i = 0; i < n; i++) pintada |= !string.IsNullOrEmpty(roupa[i].Cores470);
        w.Put((byte)(n | (pintada ? ComFamilias470 : 0)));
        for (int i = 0; i < n; i++)
        {
            PecaDeRoupa peca = roupa[i];
            w.Put(peca.Caminho);
            w.PutRgb(peca.Cor);
            if (!pintada) continue;
            byte canais = 0;
            for (int j = 0; j < 8; j++)
                if (peca.Cor470(j) != null) canais |= (byte)(1 << j);
            w.Put(canais);
            for (int j = 0; j < 8; j++)
                if (peca.Cor470(j) is { } c)
                {
                    w.Put(c.R);
                    w.Put(c.G);
                    w.Put(c.B);
                }
        }
    }

    private static void GetRoupa470(NetDataReader r, List<PecaDeRoupa> roupa)
    {
        int cabecalho = r.GetByte();
        bool pintada = (cabecalho & ComFamilias470) != 0;
        int n = cabecalho & ~ComFamilias470;
        if (n > Appearance.MaxRoupa) throw new System.IO.InvalidDataException();
        for (int i = 0; i < n; i++)
        {
            // Ler toda a peca antes de descartar um caminho comprido demais. Ha mais dados depois dela.
            string caminho = r.GetString(120);
            var peca = new PecaDeRoupa(caminho, r.GetRgb());
            int canais = pintada ? r.GetByte() : 0;
            if (canais != 0)
            {
                if (peca.Cor != null || caminho.Length == 0 || canais >= 1 << PaletaRoupa470.Canais(caminho))
                    throw new System.IO.InvalidDataException();
                for (int j = 0; j < 8; j++)
                    if ((canais & (1 << j)) != 0)
                        peca = peca.Pintar470(j, new Rgb(r.GetByte(), r.GetByte(), r.GetByte()));
            }
            if (caminho.Length > 0) roupa.Add(peca);
        }
    }

    // O pedido identifica a peca que o painel viu. A resposta de uma tela velha nao repinta outra roupa.
    public static string Roupa470(int slot, PecaDeRoupa antes, PecaDeRoupa depois)
    {
        if ((uint)slot >= Appearance.MaxRoupa || antes.Caminho != depois.Caminho || depois.Cor != null || !depois.Valida470()) return "";
        string original = antes.Cor is { } c ? $"{c.R:X2}{c.G:X2}{c.B:X2}" : antes.Cores470;
        return $"{slot}|{antes.Caminho}|{original}|{depois.Cores470}";
    }

    public static PecaDeRoupa? LerRoupa470(string arg, IReadOnlyList<PecaDeRoupa> roupa, out int slot)
    {
        slot = -1;
        if (arg.Length < 4 || arg.Length > MaxArgDeVerbo || arg[1] != '|') return null;
        int indice = arg[0] - '0';
        if ((uint)indice >= (uint)roupa.Count || indice >= Appearance.MaxRoupa) return null;
        PecaDeRoupa antes = roupa[indice];
        if (PaletaRoupa470.Canais(antes.Caminho) == 0) return null;
        var depois = new PecaDeRoupa(antes.Caminho, null, arg[(arg.LastIndexOf('|') + 1)..]);
        if (arg != Roupa470(indice, antes, depois)) return null;
        slot = indice;
        return depois;
    }

    /// <summary>
    /// A aparencia escolhida na criacao. Vai junto do JoinRequest porque no desenho do dono
    /// TODA a criacao acontece antes de conectar -- quando a conexao abre, o personagem ja
    /// esta pronto. O servidor SANEIA o que chegar contra o catalogo dele.
    /// </summary>
    public static void PutAppearance(this NetDataWriter w, Appearance a)
    {
        w.Put((byte)a.Corpo);
        w.Put((byte)a.Tom);
        w.PutRgb(a.CorPele);
        w.Put(a.Cabelo);
        w.PutRgb(a.CorCabelo);
        w.PutRgb(a.CorOlho);
        PutRoupa470(w, a.Roupa);

        // OS CORPOS DAS FORMAS DO FROST DEMON, no fim do pacote. Vazio pra todas as outras racas,
        // e ai custa um byte -- o preco de nao ter um segundo pacote so pra uma raca.
        int quantos = Math.Min(a.FormasDeFrost.Count, FormasDeFrost.Total);
        Span<byte> canais = stackalloc byte[FormasDeFrost.Total];
        byte presentes = MascaraFrost466(a, canais);
        byte doCorpo481 = MascaraCorpo481(a);
        w.Put((byte)(quantos | (presentes == 0 ? 0 : ComTintasFrost466) | (doCorpo481 == 0 ? 0 : ComCoresDoCorpo481)));
        for (int i = 0; i < quantos; i++) w.Put(a.FormasDeFrost[i]);
        if (presentes != 0) PutTintasFrost466(w, a, presentes, canais);
        if (doCorpo481 != 0) PutCoresDoCorpo481(w, a, doCorpo481);

        // A COR DA CHAMA DESTE CORPO, no fim de tudo. Quatro bytes (ver `PutRgb`), uma vez por
        // pessoa por zona -- o `PeerLook` nao repete.
        //
        // SEM TOLERANCIA A BUILD ANTIGO, de proposito -- e quem garante isso deixou de ser o costume
        // ("cliente e servidor sobem juntos") e passou a ser a PORTA: o servidor recusa, no pedido de
        // conexao, o cliente de outra versao (`Core/Versao.cs`, `FioDaVersao`,
        // `GameServer.AoPedirConexao`), e o cliente confere a do servidor antes de mandar o login.
        // Era este comentario que dizia "SEM BUMP DE VERSAO": com servidor dedicado e jogador com
        // build de outro dia, o desencontrado entrava e lia este pacote torto. O precedente do campo
        // anexado e o proprio `FormasDeFrost` logo acima. O que isso EXIGE e que escrita e leitura
        // andem no mesmo commit -- um dos dois sozinho desalinha o pacote inteiro, e o `SlotList`
        // manda tres aparencias em fila -- E QUE A VERSAO SUBA quando um layout destes mudar: campo
        // novo escrito a mao dentro de um pacote a impressao digital do protocolo nao enxerga.
        w.PutRgb(a.CorAura);

        // E A COR DO TIRO logo depois -- o SEGUNDO sorteio do original (`CharacterCreation.dm:28`),
        // que este port tinha colapsado no primeiro. Mesmos quatro bytes, mesma disciplina de
        // "escrita e leitura andam no mesmo commit" do bloco acima. Ver `Appearance.CorKi`, que
        // explica por que a chama e o tiro nao podem compartilhar a cor.
        w.PutRgb(a.CorKi);

        // (2026-12-18, o pedido 448) Um byte sem escolhas. Um por forma alterada e tres por cor, inclusive preto.
        PutPaleta448(w, a, false);
    }

    public static Appearance GetAppearance(this NetDataReader r)
    {
        var a = r.GetAppearanceAntes430();
        if (!GetPaleta448(r, a, false)) throw new System.IO.InvalidDataException();
        return a;
    }

    // (2026-12-18, o pedido 430) A versao 1 de vistos.dat termina em CorKi, sem o byte de tintas do Janemba.
    // Esta parte e comum aos dois formatos. A leitura do fio sempre exige o sufixo novo.
    internal static Appearance GetAppearanceAntes430(this NetDataReader r)
    {
        var a = new Appearance
        {
            Corpo = r.GetByte(),
            Tom = r.GetByte(),
            CorPele = r.GetRgb(),
            Cabelo = r.GetString(40),
            CorCabelo = r.GetRgb(),
            CorOlho = r.GetRgb(),
        };
        GetRoupa470(r, a.Roupa);

        // MESMO TETO DO PROTOCOLO, pela mesma razao da roupa: o byte diz ate 255, e ler 255 nomes
        // de um cliente forjado seria trabalho de graca. O que passar do teto e ignorado, e quem
        // decide se o nome existe mesmo e `FormasDeFrost.Sanear`, no servidor.
        int byteDeFormas = r.GetByte();
        int nf = byteDeFormas & ~(ComTintasFrost466 | ComCoresDoCorpo481);
        bool pintado = (byteDeFormas & ComTintasFrost466) != 0;
        if (nf > FormasDeFrost.Total) throw new System.IO.InvalidDataException();
        for (int i = 0; i < nf; i++)
        {
            string corpo = r.GetString(64);
            if (pintado && Array.IndexOf(FormasDeFrost.Catalogo, corpo) < 0) throw new System.IO.InvalidDataException();
            if (corpo.Length > 0) a.FormasDeFrost.Add(corpo);
        }
        if (pintado && !GetTintasFrost466(r, a, false)) throw new System.IO.InvalidDataException();
        if ((byteDeFormas & ComCoresDoCorpo481) != 0 && !GetCoresDoCorpo481(r, a)) throw new System.IO.InvalidDataException();

        // A COR DA CHAMA, no fim de tudo -- na MESMA ordem do `PutAppearance`. Nulo aqui e legitimo
        // e nao e defeito: quem le DERIVA (ver `Appearance.CorAura`). No caminho de entrada
        // (`CreateChar`) ela e descartada de qualquer jeito, porque quem sorteia e o servidor.
        a.CorAura = r.GetRgb();
        a.CorKi = r.GetRgb();   // na MESMA ordem do `PutAppearance`. Nulo aqui tambem deriva.
        return a;
    }

    /// <summary>
    /// O INVENTARIO INTEIRO, do servidor pro dono. Ele e pequeno (ate 30 pares) e muda pouco, entao
    /// nao vale a pena um pacote de delta: mandar a lista toda quando ela muda e mais simples e nao
    /// tem o modo de falha do delta, que e ficar dessincronizado sem ninguem perceber.
    /// </summary>
    /// <param name="vestindo">
    /// AS PECAS QUE O DONO VESTE AGORA, no fim do pacote -- a fileira "vestindo" da mochila (dono, 2026-10-08).
    /// Elas viajam AQUI, e nao sao lidas do `PeerLook` do proprio corpo, porque o `PeerLook` leva a aparencia que
    /// o MUNDO ve (`GameServer.VisualVisivel`): fundido ou disfarcado, o que ele mostra nao e o guarda-roupa de
    /// quem joga. O formato de cada peca e o do `PutAppearance` (caminho + cor).
    /// </param>
    /// <param name="esferas">
    /// (2026-10-19) AS ESFERAS DO DRAGAO NA MAO, depois das pecas: o id de cada uma (`EsferaNaMochila`). Elas nao moram na
    /// mochila -- nao ocupam os 30 nem vao pro save --, mas a tela as desenha como slots (dono). Sem lista, vai o zero.
    /// </param>
    public static void PutInventario(this NetDataWriter w, Jandirus.Core.Items.Inventario inv,
                                     IReadOnlyList<PecaDeRoupa> vestindo, IReadOnlyList<string>? esferas = null)
    {
        w.Put((byte)Math.Min(inv.Pilhas.Count, Jandirus.Core.Items.Inventario.Slots));
        for (int i = 0; i < inv.Pilhas.Count && i < Jandirus.Core.Items.Inventario.Slots; i++)
        {
            w.Put(inv.Pilhas[i].Id);
            w.Put((ushort)Math.Clamp(inv.Pilhas[i].Quantidade, 0, ushort.MaxValue));
        }

        PutRoupa470(w, vestindo);

        int ne = Math.Min(esferas?.Count ?? 0, Jandirus.Core.Magic.EsferaNaMochila.TetoNoPacote);
        w.Put((byte)ne);
        for (int i = 0; i < ne; i++) w.Put(esferas![i]);
    }

    public static Jandirus.Core.Items.Inventario GetInventario(this NetDataReader r, List<PecaDeRoupa> vestindo)
    {
        var inv = new Jandirus.Core.Items.Inventario();
        int n = Math.Min((int)r.GetByte(), Jandirus.Core.Items.Inventario.Slots);
        for (int i = 0; i < n; i++)
        {
            // (2026-12-20, o pedido 470) A paleta faz parte do id e pode faze-lo passar de 64.
            string id = r.GetString(MaxIdDaPilha470);
            int q = r.GetUShort();
            if (id.Length > 0 && q > 0) inv.Pilhas.Add(new Jandirus.Core.Items.Pilha(id, q));
        }

        vestindo.Clear();
        GetRoupa470(r, vestindo);

        // (2026-10-19) AS ESFERAS DO DRAGAO NA MAO entram na lista da tela DEPOIS dos itens, um slot cada -- alem dos 30, porque
        // nao ocupam espaco da mochila (ver `PutInventario`). Id que nao e de esfera nao entra.
        int ne = Math.Min((int)r.GetByte(), Jandirus.Core.Magic.EsferaNaMochila.TetoNoPacote);
        for (int i = 0; i < ne; i++)
        {
            string id = r.GetString(64);
            if (Jandirus.Core.Magic.EsferaNaMochila.Ler(id) != null) inv.Pilhas.Add(new Jandirus.Core.Items.Pilha(id, 1));
        }
        return inv;
    }

    public static NetDataWriter Begin(C2S id) { var w = new NetDataWriter(); w.Put((byte)id); return w; }
    public static NetDataWriter Begin(S2C id) { var w = new NetDataWriter(); w.Put((byte)id); return w; }

    // =====================================================================
    // O ESTADO DAS ARVORES NO PACOTE `S2C.Skills`
    // =====================================================================
    /// <summary>
    /// A CAUDA DO `S2C.Skills`: o que o `growbranches()` de cada arvore produziu pra este personagem.
    ///
    /// ============================ POR QUE O RESULTADO, E NAO OS CONTADORES ============================
    /// O cliente rodava `SkillBook.PodeAprender` com um livro que so tinha os paths aprendidos:
    /// `Destravadas` sempre vazio, tier de arvore nenhum, skill acesa nenhuma. Mesmo com o servidor
    /// abrindo a Martial Skill, a tela nao sabia.
    ///
    /// Havia duas saidas: mandar os CONTADORES da ficha (`bodyskill`, `kieffusionskill`, `lssj`...)
    /// e deixar o cliente reavaliar as regras, ou mandar o RESULTADO (arvores abertas, tier de cada
    /// uma, skills acesas e apagadas). Vai o resultado, por tres razoes:
    ///   1. o cliente nao tem `Fighter`. Os contadores sao campos dele, lidos por reflexao pelo nome
    ///      do DM; mandar contadores obrigaria o cliente a criar meia ficha so pra avaliar;
    ///   2. `invested` depende de QUAIS skills foram ensinadas (copia ensinada nao investe,
    ///      `teachable.dm:53-56`), e a marca de ensino e do servidor -- com contadores o cliente
    ///      calcularia um tier diferente do servidor e a tela discordaria do balcao;
    ///   3. o resultado e pequeno (meia duzia de arvores) e e literalmente o que a tela pinta.
    /// O cliente continua rodando o MESMO `SkillBook.Avaliar` do Core sobre esse estado -- a regra
    /// de recusa e uma so; o que muda e de onde vem o estado. A recusa em si NAO viaja: ela e
    /// calculada nas duas pontas pela mesma funcao, e mandar uma segunda copia dela e o jeito de as
    /// duas divergirem.
    /// =================================================================================================
    ///
    /// Layout (depois dos campos antigos do pacote, pra quem ja le nao mudar):
    ///     u16 nDestravadas, string[]                  -- arvores que o progresso abriu
    ///     u16 nArvores; por arvore:
    ///         string path; u8 tier; u16 investido; u16 proximoInvestir; u8 proximoTier;
    ///         u16 nAcesas, string[]; u16 nApagadas, string[]
    ///     u16 nVerbos, string[]                       -- os verbs que este personagem pode acionar HOJE
    ///     u16 nSemReembolso, string[]                 -- as aprendidas que NAO devolvem marco se esquecidas
    ///
    /// ============================ AS QUE NAO DEVOLVEM MARCO VIAJAM PELO MESMO MOTIVO ============================
    /// O botao de esquecer da ficha prometia "reembolsa N" pra toda skill, e o servidor so paga pelo que foi
    /// COMPRADO com marcos (`SkillBook.FoiComprada`): a herdada pela absorcao Namekuseijin, a que um admin deu, a
    /// ensinada, a do kit do cargo e a emprestada pela fusao nao devolvem nada. Quem sabe e o servidor -- a compra
    /// e do livro DELE, e o kit e a fusao sao estado de agora --, entao vai o RESULTADO da pergunta que o
    /// `skill_esquecer` faz (`GameServer.SkillsSemReembolso`), e a tela escreve o que ele vai fazer. Ia a
    /// lista das que NAO devolvem porque ela era a curta: quase tudo num livro foi comprado. (2026-12-09, o
    /// pedido 357) Desde que o `skill_esquecer` parou de devolver marco, a lista e TODAS as aprendidas -- e o
    /// cliente de antes desta versao, que le a mesma cauda, ja escreve "nao devolve marco" em toda ficha.
    /// ==========================================================================================================
    ///
    /// ============================ OS VERBS ATIVOS VIAJAM PELO MESMO MOTIVO ============================
    /// O cliente montava os botoes de tecnica so do CATALOGO (`Skill.Verbos` das aprendidas). Os verbs
    /// concedidos por NIVEL (o Hokuto Hyakuretsu Ken no nivel 2 do Hokuto no Shinken -- 60 dos 189 do
    /// jogo) e os por CASA (a Trindade) nao estao em skill nenhuma: estao no `niveis.json` cruzado com o
    /// NIVEL ATUAL, e o nivel e do servidor (decisao de 2026-09-01: ele nao viaja). Entao o servidor
    /// manda o RESULTADO -- a mesma lista que o `SabeTecnica` aceita (`TecnicasDe`) -- e o botao nasce
    /// dela. Sem esta cauda, 16 golpes do lote G10 e 13 do G7 tinham corpo, porta e NENHUM botao.
    /// ================================================================================================
    /// </summary>
    public static void PorEstadoDeSkills(NetDataWriter w, SkillBook livro, IReadOnlyList<string> verbos,
                                         IReadOnlyList<string> semReembolso,
        Jandirus.Core.Combat.ArteDeKi kame = Jandirus.Core.Combat.ArteDeKi.Kamehameha1)
    {
        w.Put((ushort)livro.Destravadas.Count);
        foreach (string p in livro.Destravadas) w.Put(p);

        w.Put((ushort)livro.Arvores.Count);
        foreach (EstadoDeArvore e in livro.Arvores)
        {
            w.Put(e.Path);
            w.Put((byte)Math.Clamp(e.Tier, 0, 255));
            w.Put((ushort)Math.Clamp(e.Investido, 0, ushort.MaxValue));
            w.Put((ushort)Math.Clamp(e.ProximoInvestir, 0, ushort.MaxValue));
            w.Put((byte)Math.Clamp(e.ProximoTier, 0, 255));
            w.Put((ushort)e.Acesas.Count);
            foreach (string p in e.Acesas) w.Put(p);
            w.Put((ushort)e.Apagadas.Count);
            foreach (string p in e.Apagadas) w.Put(p);
        }

        w.Put((ushort)Math.Min(verbos.Count, ushort.MaxValue));
        foreach (string v in verbos) w.Put(v);

        w.Put((ushort)Math.Min(semReembolso.Count, ushort.MaxValue));
        foreach (string p in semReembolso) w.Put(p);
        // (2026-12-19, o pedido 453) Somente a variante visual que saiu para este personagem. A semente fica no servidor.
        w.Put((ushort)kame);
    }

    /// <summary>
    /// A REVISAO DO LAYOUT DA CAUDA DO `S2C.Skills`. **NAO VIAJA NO FIO**: existe pra a impressao digital do
    /// protocolo (`FioDaVersao.DigitalDoProtocolo`, que le toda `const` desta pasta) mudar junto com a cauda. Campo
    /// escrito a mao dentro de um pacote ela nao enxerga, e sem isto um jogo de outro build entraria e leria a
    /// cauda torta -- alem do fim do pacote, no caso do campo novo. QUEM MEXER NO LAYOUT DE
    /// <see cref="PorEstadoDeSkills"/> SOBE ESTE NUMERO, e a porta recusa o desencontrado ("mesma versao, builds
    /// diferentes"). 2 = a lista das que nao devolvem marco (2026-10-11).
    /// </summary>
    public const int RevisaoDaCaudaDeSkills = 3;

    /// <summary>O espelho de <see cref="PorEstadoDeSkills"/> -- o cliente e a bancada leem por aqui.</summary>
    public static (List<string> Destravadas, List<EstadoDeArvore> Arvores, List<string> Verbos, List<string> SemReembolso)
        LerEstadoDeSkills(NetDataReader r) => LerEstadoDeSkills(r, out _);

    public static (List<string> Destravadas, List<EstadoDeArvore> Arvores, List<string> Verbos, List<string> SemReembolso)
        LerEstadoDeSkills(NetDataReader r, out Jandirus.Core.Combat.ArteDeKi kame)
    {
        int nd = r.GetUShort();
        var destravadas = new List<string>(nd);
        for (int i = 0; i < nd; i++) destravadas.Add(r.GetString(96));

        int na = r.GetUShort();
        var arvores = new List<EstadoDeArvore>(na);
        for (int i = 0; i < na; i++)
        {
            var e = new EstadoDeArvore
            {
                Path = r.GetString(96),
                Tier = r.GetByte(),
                Investido = r.GetUShort(),
                ProximoInvestir = r.GetUShort(),
                ProximoTier = r.GetByte(),
            };
            int nac = r.GetUShort();
            for (int k = 0; k < nac; k++) e.Acesas.Add(r.GetString(96));
            int nap = r.GetUShort();
            for (int k = 0; k < nap; k++) e.Apagadas.Add(r.GetString(96));
            arvores.Add(e);
        }

        int nv = r.GetUShort();
        var verbos = new List<string>(nv);
        for (int i = 0; i < nv; i++) verbos.Add(r.GetString(64));

        int ns = r.GetUShort();
        var semReembolso = new List<string>(ns);
        for (int i = 0; i < ns; i++) semReembolso.Add(r.GetString(96));
        kame = (Jandirus.Core.Combat.ArteDeKi)r.GetUShort();
        return (destravadas, arvores, verbos, semReembolso);
    }
}

/// <summary>
/// A ficha viva que o servidor manda de volta pro dono. NAO vai no snapshot: BP alheio se
/// descobre com scouter ou sentido de ki, nunca de graca pelo pacote de estado.
///
/// A CLASSE vem daqui e nao da tela de criacao: o sorteio e do servidor. O cliente e o
/// ultimo a saber qual linhagem saiu, que e o que "sorteio cego" quer dizer.
/// </summary>
public struct SheetState
{
    public string Class;
    public double BP;            // o poder REAL, o que o treino sobe
    public double ExpressedBP;   // o que o mundo le
    public double Ki, MaxKi, HP;

    /// <summary>
    /// VIGOR: o folego. Nao e o STAT (`Rstamina`, que vai na ficha lenta) -- e o valor VIVO, que
    /// cai ao correr, ao socar e ao reunir energia, e volta parado.
    ///
    /// Vai na ficha rapida porque o jogador precisa VER: desde que carregar Ki passou a exigir
    /// folego e a parar sozinho quando ele acaba, ficar sem vigor virou uma coisa que acontece --
    /// e acontecer sem barra e o jogo parar de responder sem dizer por que.
    /// </summary>
    public double Vigor, VigorMax;

    /// <summary>
    /// NUTRICAO: o tanque de comida, que e de onde o vigor VOLTA.
    ///
    /// Vai na ficha rapida pelo mesmo motivo do vigor -- e mais ainda: o vigor cai sozinho e so
    /// sobe as custas disto, entao um jogador com a barra de folego caindo e sem nenhum numero de
    /// comida na tela nao tem como saber que o problema e fome. Ver `Core.Stats.Nutricao`.
    /// </summary>
    public double Nutricao, NutricaoMax;

    /// <summary>
    /// QUAO INTEIRO O CORPO ESTA, de 0 a 1 -- a "% de BP efetivo" ao lado do BP.
    ///
    /// VEM CALCULADA DO SERVIDOR, e tem que vir: ela e `expressedBP / peakexBP`, e sem scouter os
    /// DOIS chegam como <see cref="double.NaN"/> (ver `GameServer.Sigilo`). O cliente nao teria de
    /// onde tirar a razao, e mandar o `peakexBP` cru pra ele fazer a conta seria vazar poder
    /// absoluto pra quem nao tem aparelho. Razao pode; numero nao.
    ///
    /// Quem a define e o Core -- <see cref="Jandirus.Core.Stats.Fighter.Inteireza"/>. Aqui ela so viaja.
    /// </summary>
    public double Inteireza;

    // (2026-12-15, o pedido 390) Zero esconde o relogio. A barra pronta ainda nao consome tempo.
    public int AquecimentoS;

    /// <summary>
    /// O MULTIPLICADOR TOTAL sobre o BP base (`expressedBP / BP`), pra aba Forms.
    ///
    /// Mesma licenca de sigilo da <see cref="Inteireza"/>: "x345" nao diz de QUE numero, e o DM e
    /// explicito em nao esconder multiplicador. Ver <see cref="Jandirus.Core.Stats.Fighter.MultiplicadorTotal"/>.
    /// </summary>
    public double MultTotal;

    /// <summary>
    /// (v0.4.0) O QUE AS PASSIVAS E ATIVAS RACIAIS ESTAO FAZENDO AGORA -- uma linha por coisa, separadas por `\n` (vazio = nada).
    /// Ja vem escrito do servidor (`Races.EstadoRacial.LinhasDoHud`): o cliente nao tem o estado racial, e o HUD so as mostra.
    /// </summary>
    public string Raciais;

    /// <summary>
    /// ATE ONDE O KI PODE IR CARREGANDO, em RAZAO sobre o <see cref="MaxKi"/> (o `powerupcap`).
    ///
    /// A barra de Ki precisa dele pra ter pra onde crescer: de fabrica o teto e 1,4 (140% do
    /// tanque) e com as skills de power-up no talo passa de 3,8. Sem este numero o trilho teria
    /// que ser 1,0 -- que e exatamente o corte que fazia o HUD mentir acima dos 100%.
    ///
    /// Nunca menor que 1: um teto abaixo do proprio tanque nao existe e viraria divisao esquisita.
    /// </summary>
    public double TetoKi;

    public float SpeedStat;

    /// <summary>
    /// A CADENCIA do soco leve, em milissegundos, ja calculada pelo servidor. Vai na ficha
    /// porque muda com o estado: carregar Ki derruba o `Eactspeed` e o personagem passa a
    /// bater mais rapido. O cliente usa este numero pro proprio cooldown e pra duracao da
    /// animacao, entao o que o jogador ve bate com o que o servidor aceita.
    /// </summary>
    public int SocoMs;

    /// <summary>Quantos dos membros estao quebrados ou decepados -- a UI mostra o boneco.</summary>
    public byte MembrosRuins;

    /// <summary>
    /// O corpo, em bits: 1 = nocauteado, 2 = morto, 4 = guarda erguida, 8 = golpe letal.
    ///
    /// Precisa chegar ao cliente porque e ELE quem move o personagem: sem saber que esta no
    /// chao, o boneco continuaria andando enquanto o servidor recusa cada passo -- a mesma
    /// briga cliente-servidor que fazia o personagem TREMER na parede.
    /// </summary>
    public byte Estado;

    public bool KO => (Estado & 1) != 0;
    public bool Morto => (Estado & 2) != 0;
    public bool Guarda => (Estado & 4) != 0;
    public bool Letal => (Estado & 8) != 0;

    /// <summary>Tenho rabo. O snapshot nao me inclui (eu me desenho sozinho), entao vem aqui.</summary>
    public bool Rabo => (Estado & 16) != 0;

    /// <summary>
    /// ESTOU SENDO ARREMESSADO (o `KB` do original).
    ///
    /// Precisa chegar ao cliente porque o arremesso e a UNICA parte do movimento que o servidor
    /// dirige: quem esta voando nao esta dirigindo. Sem este bit o cliente continuaria integrando
    /// o input e empurrando de volta, e os dois brigariam pelo corpo -- a mesma briga que fazia o
    /// personagem tremer na parede.
    /// </summary>
    public bool Empurrado => (Estado & 32) != 0;

    /// <summary>
    /// O SEGUNDO BYTE DO CORPO. Nasce com um bit usado e sete livres.
    ///
    /// ============================ O PRIMEIRO ENCHEU, E ENCHEU POR CIMA ============================
    /// <see cref="Estado"/> parece ter espaco (KO, morto, guarda, letal, rabo, arremessado = 6 bits),
    /// mas os DOIS DE CIMA ja tem dono: `DirecaoDeitado &lt;&lt; 6` carrega o angulo do corpo caido.
    /// Quem "achasse" o 64 livre apagaria a direcao da queda -- um defeito que so aparece no instante
    /// do nocaute, e que este projeto ja pagou uma vez (o dono fotografou as duas telas com o mesmo
    /// corpo caido pra lados diferentes).
    ///
    /// UM BYTE NOVO NAO E CARO AQUI, e vale dizer por que: a ficha e um pacote PESSOAL de 5 Hz, nao o
    /// snapshot de zona de 30 Hz. Sao 5 bytes por segundo por jogador -- contra os ~110 que o pacote
    /// ja tem em `double`.
    /// =========================================================================================
    /// </summary>
    public byte Estado2;

    /// <summary>
    /// ESTOU NADANDO (o `swim` do original).
    ///
    /// ============================ POR QUE ELE VEM PELA FICHA ============================
    /// Este bit e o irmao do <see cref="Empurrado"/>, e nao por acaso: os dois sao a MESMA especie de
    /// informacao -- **como o meu corpo esta atravessando o mundo** --, e e ela que o cliente precisa
    /// pra prever o passo pela mesma regra que o servidor vai conferir. Ter um vindo pela ficha e o
    /// outro por um canal de evento seria manter duas verdades sobre a mesma pergunta.
    ///
    /// A FICHA E CONTINUA, e e isso que fecha o buraco: um canal de evento ("ligou"/"desligou")
    /// perde o estado se o pacote se perder ou se o servidor desligar o nado por um caminho que
    /// alguem esqueceu de avisar. A ficha reafirma o bit 5 vezes por segundo, e o servidor a manda na
    /// hora quando ele muda (`MandarFicha`) -- o mesmo idioma do arremesso.
    ///
    /// PRA QUEM OLHA DE FORA quem conta e a `Pose.Nadando` do snapshot: um observador nao precisa
    /// prever passo nenhum, precisa desenhar o boneco.
    /// ================================================================================
    /// </summary>
    public bool Nadando => (Estado2 & 1) != 0;

    /// <summary>
    /// ESTOU SENDO PUXADO PRA UMA FUSAO -- o `step_to` do `Potara_Fusion.dm:124-129`.
    ///
    /// ============================ ELE NAO SUBSTITUI O <see cref="Empurrado"/>: ELE O QUALIFICA ============================
    /// Durante o puxao o <see cref="Empurrado"/> tambem esta ligado, e tem que estar -- ele e o bit que
    /// faz o cliente parar de integrar tecla e so deslizar ate a ultima correcao, que e a UNICA coisa
    /// que impede as duas pontas de brigarem pelo mesmo corpo (o tremor que este projeto ja pagou duas
    /// vezes). O que este bit acrescenta e uma coisa so: **o corpo nao gira**.
    ///
    /// O arremesso desenha o corpo DEITADO na direcao do voo (`CharacterVisual.VoarPara`, uma rotacao
    /// de 90 graus por eixo) porque quem foi arremessado esta sendo jogado. Quem esta sendo puxado pra
    /// uma fusao esta de pe e caminhando pro outro -- com a rotacao do arremesso, dois lutadores
    /// atraidos no eixo vertical apareceriam de CABECA PRA BAIXO deslizando um pro outro.
    ///
    /// Um bit e nao um `if` no cliente porque quem sabe por que o corpo esta sendo dirigido e o
    /// SERVIDOR: o cliente nao tem como distinguir um arremesso de um puxao olhando a posicao.
    /// ==========================================================================================================
    /// </summary>
    public bool PuxadoNaFusao => (Estado2 & 2) != 0;

    /// <summary>
    /// ESTOU ATORDOADO (o `Stun` do `CombatState` acima de zero): nem golpeio nem ando direito.
    ///
    /// Vem pela ficha pra o HUD poder DIZER isso ao dono do corpo, e so a ele (dono, 2026-10-12: *"um aviso
    /// apenas pro jogador local q ele ta stunado/atordoado"*) -- de fora nao ha como distinguir um corpo
    /// atordoado de um parado, e era o que deixava a tecla "morta" sem explicacao.
    /// </summary>
    public bool Atordoado => (Estado2 & 4) != 0;

    /// <summary>
    /// ALGUEM ME SEGURA (o `grabber` do DM): o corpo nao anda, e apertar uma direcao e SE DEBATER
    /// (`movement handler.dm:222-255`). O cliente precisa saber pra parar de integrar a tecla (senao ele anda
    /// e e corrigido de volta trinta vezes por segundo) e mandar a INTENCAO de andar no lugar do passo.
    /// </summary>
    public bool Agarrado => (Estado2 & 8) != 0;

    /// <summary>O QUE ME SEGURA E O RABO: fraco e sem sair do lugar. Ver `Core/Combat/RaboPreso.cs`.</summary>
    public bool RaboPreso => (Estado2 & 16) != 0;

    /// <summary>Quem me segura esta apertando o meu pescoco -- o dano por segundo do estrangulamento.</summary>
    public bool Estrangulado => (Estado2 & 32) != 0;

    /// <summary>EU SEGURO ALGUEM. So pra a dica do HUD de quem agarra (o soco estrangula, o passo arremessa).</summary>
    public bool Segurando => (Estado2 & 64) != 0;

    /// <summary>
    /// EU ESTOU APERTANDO O PESCOCO DE QUEM SEGURO -- e por isso estou PLANTADO (dono, 2026-10-13: *"enquanto ta
    /// estrangulando vc n pode se mover, tendo q ficar parado"*). O servidor recusa o passo
    /// (`GameServer.PodeMexerOCorpo`); o cliente precisa saber pra nem tenta-lo, senao anda e e corrigido de volta
    /// trinta vezes por segundo. O ultimo bit do segundo byte de estado.
    /// </summary>
    public bool Estrangulando => (Estado2 & 128) != 0;

    /// <summary>
    /// QUANTO FALTA PRA EU ME SOLTAR, de 0 a 100 -- o `grabCounter` contra o alvo dele (`20/escapechance`).
    /// Zero fora de um agarrao. E razao sobre si mesmo: nao diz o poder de ninguem, so o quanto a luta andou.
    /// </summary>
    public byte Escape;

    /// <summary>
    /// (v0.3.0) O TERCEIRO BYTE DO CORPO -- os dois primeiros estao cheios. Bit 0: <see cref="EmVisita"/>; bit 1 (2026-10-17):
    /// <see cref="Enterrado"/>; bit 2 (2026-10-23): <see cref="SoRasteja"/>; cinco livres.
    /// </summary>
    public byte Estado3;

    /// <summary>
    /// ESTOU MORTO COM O PASSE DO ENMA, entre os vivos (`Alem.EmVisita`) -- ou (v0.3.2) DE PASSAGEM pela Transmissao
    /// (`ServerPlayer.EmPassagem`): de pe, e nao o cadaver. O cliente precisa saber
    /// pra NAO se deitar (`LocalPlayer.Caido`): fora do Outro Mundo o lugar diria "cadaver", e quem sabe do passe e o
    /// servidor. Vem pela ficha pelo motivo do nado: e estado do MEU corpo que muda como eu ando.
    /// </summary>
    public bool EmVisita => (Estado3 & 1) != 0;

    /// <summary>
    /// (2026-10-17) ESTOU ENTERRADO -- a larva do bio-androide debaixo da terra (`GameServer.Larva.cs`): o corpo nao anda e os outros nao o
    /// veem (o `Oculto` do snapshot). Vem pela ficha pelo motivo do nado: e estado do MEU corpo que muda como eu ando -- e como eu me vejo.
    /// </summary>
    public bool Enterrado => (Estado3 & 2) != 0;

    /// <summary>
    /// (2026-10-23, bit 2 do <see cref="Estado3"/>) SO A GRAVIDADE ME SEGURA, E EU ME ARRASTO: desmaiado pelo esmagamento, ou preso de pe
    /// pela razao 4 (dono). O passo vale, a 1/4 -- ja no <see cref="SpeedStat"/> desta mesma ficha --, e a corrida nao. O cliente nao tem
    /// como saber POR QUE o corpo caiu; quem sabe e o servidor (`GameServer.SoAGravidadeSegura`). Vem pela ficha pelo motivo do nado.
    /// </summary>
    public bool SoRasteja => (Estado3 & 4) != 0;

    /// <summary>Nem anda nem golpeia: caido ou morto.</summary>
    public bool Imobilizado => KO || Morto;

    // =====================================================================
    // AS RAZOES, NUM LUGAR SO
    // =====================================================================
    /// <summary>
    /// ============================ UMA FONTE, UMA EXPRESSAO ============================
    /// O Ki em razao do tanque. Parece obvio demais pra virar propriedade, e virou justamente pelo
    /// bug que o dono relatou: o HUD e as duas abas do menu P escreviam `Ki / MaxKi` cada um por
    /// si. A FONTE ja era a mesma (este struct), mas a EXPRESSAO estava copiada em tres lugares --
    /// e o dia em que uma delas passou por um widget que cortava em 100% as tres passaram a
    /// discordar, com a que mente sendo a que o jogador olha a partida inteira.
    ///
    /// Copia de conta e o defeito; ter tres consumidores nao e. Com a conta aqui, mexer nela mexe
    /// nas tres telas ou em nenhuma.
    ///
    /// NAO TEM TETO EM 1: acima do tanque o Ki e linear e vira poder de verdade (Ki a 118% da
    /// 1,18x de BP). Quem quiser desenhar isso usa o <see cref="TetoKi"/> como fim do trilho.
    /// ==================================================================================
    /// </summary>
    public readonly double RazaoDeKi => MaxKi > 0 ? Ki / MaxKi : 0;

    /// <summary>O folego em razao. Mesma regra da <see cref="RazaoDeKi"/>: uma conta, um lugar.</summary>
    public readonly double RazaoDeVigor => VigorMax > 0 ? Vigor / VigorMax : 0;

    /// <summary>O tanque de comida em razao. Mesma regra.</summary>
    public readonly double RazaoDeNutricao => NutricaoMax > 0 ? Nutricao / NutricaoMax : 0;

    /// <summary>O fim do trilho da barra de Ki, em razao. Nunca abaixo de 1 (ver <see cref="TetoKi"/>).</summary>
    public readonly double TrilhoDeKi => Math.Max(TetoKi, 1);

    public void Write(NetDataWriter w)
    {
        w.Put(Class); w.Put(BP); w.Put(ExpressedBP);
        w.Put(Ki); w.Put(MaxKi); w.Put(HP); w.Put(Vigor); w.Put(VigorMax);
        w.Put(Nutricao); w.Put(NutricaoMax);
        w.Put(Inteireza); w.Put(MultTotal); w.Put(TetoKi);
        w.Put(SpeedStat);
        w.Put(SocoMs); w.Put(MembrosRuins); w.Put(Estado); w.Put(Estado2); w.Put(Escape);
        w.Put(Estado3);
        w.Put(Raciais ?? "");
        w.Put(AquecimentoS);
    }

    public static SheetState Read(NetDataReader r) => new()
    {
        Class = r.GetString(32), BP = r.GetDouble(), ExpressedBP = r.GetDouble(),
        Ki = r.GetDouble(), MaxKi = r.GetDouble(), HP = r.GetDouble(),
        Vigor = r.GetDouble(), VigorMax = r.GetDouble(),
        Nutricao = r.GetDouble(), NutricaoMax = r.GetDouble(),
        Inteireza = r.GetDouble(), MultTotal = r.GetDouble(), TetoKi = r.GetDouble(),
        SpeedStat = r.GetFloat(),
        SocoMs = r.GetInt(), MembrosRuins = r.GetByte(), Estado = r.GetByte(),
        Estado2 = r.GetByte(),
        Escape = r.GetByte(),
        Estado3 = r.GetByte(),
        Raciais = r.GetString(2048),
        AquecimentoS = r.GetInt(),
    };
}

/// <summary>
/// O resumo de um slot, do jeito que a tela de selecao precisa: quem e, e como ele se parece.
/// Vai a aparencia inteira junto porque o retrato do slot e o proprio boneco montado -- e o
/// mesmo desenho que vai andar no mundo, nao uma foto guardada a parte.
/// </summary>
public struct SlotInfo
{
    public bool Ocupado;
    public string Nome, Raca, Classe, Genero;
    public int Idade;
    public double BP;
    /// <summary>(2026-12-23, o pedido 482) O tamanho escolhido na criacao, e se ele ainda esta na hora de bebe: os dois pro retrato.</summary>
    public Tamanho Tamanho;
    public bool Bebe;
    public Appearance Visual;

    /// <summary>
    /// (v0.3.0) A RACA SORTEADA DESTA VAGA VAZIA, no modo de racas aleatorias do servidor, e a sub-raca dela (vazias no modo
    /// padrao). So existem em vaga vazia, e so nela vao pro fio -- a criacao abre com elas. Ver `GameServer.ModoDeRacas.cs`.
    /// </summary>
    public string RacaSorteada, LinhagemSorteada;

    /// <summary>
    /// (2026-10-19) A CLASSE DE FROST DEMON DESTA VAGA VAZIA -- `"Frost Demon"` ou `"Mutant Frost Demon"`, sorteada pelo servidor
    /// e guardada na conta (`GameServer.ClasseDoFrostNaCriacao`). A criacao so a le se a raca escolhida for o Frost Demon: e ela
    /// que decide se a tela de formas tem tres corpos ou sete, como no DM (`body_custom.dm:197-203`). Vazia na vaga ocupada.
    /// </summary>
    public string ClasseDoFrost;

    public void Write(NetDataWriter w)
    {
        w.Put(Ocupado);
        if (!Ocupado) { w.Put(RacaSorteada ?? ""); w.Put(LinhagemSorteada ?? ""); w.Put(ClasseDoFrost ?? ""); return; }
        w.Put(Nome); w.Put(Raca); w.Put(Classe); w.Put(Genero);
        w.Put(Idade); w.Put(BP); w.Put((byte)((int)Tamanho | (Bebe ? 4 : 0)));
        w.PutAppearance(Visual);
    }

    public static SlotInfo Read(NetDataReader r)
    {
        var s = new SlotInfo { Ocupado = r.GetBool() };
        if (!s.Ocupado)
        {
            s.RacaSorteada = r.GetString(24); s.LinhagemSorteada = r.GetString(32);
            s.ClasseDoFrost = r.GetString(32);
            s.Visual = new Appearance();
            return s;
        }
        s.Nome = r.GetString(24); s.Raca = r.GetString(24);
        s.Classe = r.GetString(32); s.Genero = r.GetString(8);
        s.Idade = r.GetInt(); s.BP = r.GetDouble();
        byte corpo = r.GetByte();
        (s.Tamanho, s.Bebe) = ((Tamanho)(corpo & 3), (corpo & 4) != 0);
        s.Visual = r.GetAppearance();
        return s;
    }
}

/// <summary>Estado de uma entidade dentro de um snapshot.</summary>
public struct EntityState
{
    public int Id;
    public Vec2 Pos;

    /// <summary>
    /// HA QUANTOS MILISSEGUNDOS <see cref="Pos"/> VALIA, contados do `servidorMs` que abre o snapshot.
    /// A hora da amostra, no relogio do servidor, e `servidorMs - IdadeMs`.
    ///
    /// ============================ POR QUE O SNAPSHOT PRECISOU DE HORA ============================
    /// O servidor nao integra o jogador: `pl.Pos` so muda quando chega um `InputState`, e o input
    /// chega a 30 Hz num relogio que NAO e o do tique. Dois relogios livres da mesma frequencia
    /// batem: ora ZERO inputs caem entre dois tiques (o snapshot repete a posicao -- o corpo
    /// congela um quadro) ora DOIS (a posicao anda o dobro -- o corpo salta). O tamanho do salto
    /// cresce com a velocidade, e era exatamente a queixa: "micro teleportes, pior quando o player
    /// e rapido". O cliente, sem hora nenhuma, carimbava cada amostra com a hora de CHEGADA, e
    /// isso transformava o degrau do tique e o jitter do fio em movimento.
    ///
    /// Com a idade, a posicao repetida em dois tiques tem a MESMA hora (o cliente descarta a copia)
    /// e a posicao que andou o dobro tem a hora certa (o trecho se estende pelo intervalo real).
    /// O corpo desenhado passa a andar no relogio de quem o move, e nao no do tique.
    ///
    /// ============================ POR QUE UM BYTE, RELATIVO E COM SINAL ============================
    /// A hora absoluta custaria 4 bytes por corpo; relativa ao cabecalho, um byte basta -- um corpo
    /// com dono na tela tem idade de poucas dezenas de ms (o cliente manda input a 30 Hz mesmo
    /// parado). Quem passa disso e o corpo que ninguem move (NPC parado, jogador nocauteado cujo
    /// cliente parou de mandar): pra esse a idade SATURA em <see cref="IdadeSaturada"/>, e o
    /// `RemotePlayer` sabe ler a saturacao (ver `RemotePlayer.Receive`, "amostra saturada"). O corpo
    /// que o SERVIDOR move tem idade ZERO: ele vale agora.
    ///
    /// COM SINAL porque a traducao do relogio do cliente e SUAVIZADA (ver `DeslocamentoDeRelogio.Deslizar`):
    /// enquanto ela desliza, a hora traduzida pode cair alguns ms DEPOIS do tique. Cortar isso em
    /// zero devolveria exatamente o degrau que a suavizacao existe pra tirar -- entao a idade vai
    /// negativa, ate -128 ms, e o cliente a soma como qualquer outra.
    ///
    /// Custo no fio: +1 byte por corpo por tique, +4 por snapshot. Os dois sao pagos por todo mundo
    /// porque a informacao e de todo mundo: nao ha corpo cuja hora nao interesse a quem o desenha.
    /// ==================================================================================
    /// </summary>
    public sbyte IdadeMs;

    /// <summary>O teto da idade: a partir daqui ela nao diz mais ha quanto tempo, so "ha muito".</summary>
    public const sbyte IdadeSaturada = sbyte.MaxValue;

    public byte Facing;
    public bool Moving;
    public Protocol.Pose Pose;

    /// ============================ E A VIDA ALHEIA NAO VIAJA MAIS ============================
    /// Havia aqui um `byte Vida` (0-100) que ia pra TODA a zona, todo tique, e alimentava a
    /// barrinha sobre a cabeca. Os dois sairam a pedido do dono: *"n deveria dar pra ver o hp dos
    /// outros, so ter uma ideia com base nos FERIMENTOS"*.
    ///
    /// DIVERGENCIA DELIBERADA DO BYOND -- a barra de vida/Ki sobre a cabeca foi portada de la de
    /// proposito, e agora e retirada de proposito. O que se GANHA: a vida do outro deixa de ser
    /// numero e passa a ser o CORPO dele (hematoma, sangue, rasgo na roupa, membro arrancado), que
    /// e o mesmo sigilo que o BP ja tem sem scouter. O que se PERDE, e e real: nao da mais pra
    /// saber quanto falta pra derrubar alguem -- so "ele esta destrocado".
    ///
    /// APAGAR SO O DESENHO SERIA MEIA SOLUCAO: com o byte no fio a informacao continuaria no jogo
    /// e voltaria na primeira tela que alguem escrevesse. Este port ja pagou essa conta uma vez, no
    /// sigilo do BP, onde escrever o corte nao foi aplicar o corte.
    ///
    /// QUEM CONTA A HISTORIA AGORA e o pacote `S2C.Feridas` (ver `GameServer.Feridas.cs`): 5 bytes
    /// de mascara por regiao + 1 de membros arrancados, GRAU e nao numero, ja mandados pra zona
    /// inteira e so quando mudam. O dono da ficha continua recebendo a PROPRIA vida pelo `S2C.Sheet`
    /// -- a HUD depende disso e nao mudou.
    /// =======================================================================================

    /// <summary>
    /// Este personagem tem RABO agora. Vai num bit que ja estava sobrando no byte de
    /// direcao/pose (o 0x20) -- entao ver o rabo de todo mundo custa ZERO byte a mais.
    /// Precisa vir por tick e nao no pacote de aparencia porque o rabo E ARRANCAVEL: quem
    /// esta olhando tem que ver ele sumir na hora.
    /// </summary>
    public bool Rabo;

    /// <summary>
    /// Este corpo esta OCULTO (a Invisibility do original). Outro bit que sobrava no mesmo
    /// byte (0x40).
    ///
    /// ESCONDER E DO CLIENTE, e o original faz igual -- o `invisibility` do BYOND e filtro de
    /// desenho, o cliente sempre soube a posicao. Filtrar no servidor exigiria um buffer de
    /// snapshot POR DESTINATARIO, e hoje uma zona inteira compartilha um so; pagar isso pra
    /// uma tecnica de duas racas seria caro no lugar errado. Fica anotado como o que e: quem
    /// mexer no cliente ve por baixo do invisivel.
    /// </summary>
    public bool Oculto;

    /// <summary>
    /// ESTA REUNINDO ENERGIA (a tecla C segurada) -- a aura de power-up.
    ///
    /// POR QUE ISTO VAI NO SNAPSHOT e nao pelo canal de `Efeito`. O canal de efeito e PESSOAL
    /// (`MandarEfeito` escreve pro peer de um jogador so), e power-up nao e coisa pessoal: ver o
    /// adversario juntar poder na sua frente e informacao de COMBATE -- e o aviso de que o proximo
    /// golpe vem mais forte, e a deixa pra atacar antes que ele termine. Esconder isso de quem
    /// esta lutando tiraria a leitura da luta.
    ///
    /// PRECISOU DE UM BYTE NOVO porque o de flags encheu: direcao (2 bits) + pose (3) + rabo +
    /// oculto + andando = 8. Este segundo byte nasce com um bit usado e sete livres, e e onde os
    /// proximos estados de zona devem entrar em vez de espremer o primeiro.
    /// </summary>
    public bool Carregando;

    /// <summary>Passou dos 100% de Ki: a aura FECHA, mais forte que a de simples carga.</summary>
    public bool Sobrecarregado;

    /// <summary>Caido ou voando: o corpo desenha DEITADO, e o `Facing` vira a direcao da cabeca.</summary>
    public bool Deitado;

    /// <summary>Correndo de verdade (concedido pelo servidor). Ver <see cref="BitCorrendo"/>.</summary>
    public bool Correndo;

    /// <summary>Este corpo esta VOANDO. Ver <see cref="BitVoando"/>.</summary>
    public bool Voando;

    /// <summary>
    /// ESTE CORPO ESTA SEM REDEAS: quem o dirige e o SERVIDOR, nao quem esta na frente da tela.
    /// Ver <see cref="BitSemRedeas"/>.
    /// </summary>
    public bool SemRedeas;

    /// <summary>Este corpo esta pilotando uma nave. Ver <see cref="BitPilotando"/>.</summary>
    public bool Pilotando;

    /// <summary>
    /// A que altura, em pixels (0 = chao). So chega quando <see cref="Voando"/> -- ver
    /// <see cref="BitVoando"/>.
    /// </summary>
    public float Altitude;

    private const byte BitCarregando = 0x01;
    private const byte BitSobrecarregado = 0x02;

    /// <summary>
    /// ESTE CORPO ESTA DEITADO -- nocauteado ou sendo arremessado.
    ///
    /// PRECISOU VIAJAR NO SNAPSHOT porque o angulo do corpo caido so existia na FICHA, e ficha e
    /// pessoal: quem via o outro cair nunca soube pra que lado ele tinha caido, e quem estava
    /// voando aparecia DE PE pros outros. O dono pegou os dois -- "n ta sincronizando com os
    /// outros clientes".
    ///
    /// A DIRECAO REUSA O CAMPO DE `Facing` que ja esta no pacote: deitado, ele deixa de significar
    /// "pra onde olha" e passa a significar "pra onde a cabeca aponta". Com o corpo em pe as duas
    /// perguntas tem a mesma resposta, entao nao ha byte novo -- so um bit dos seis que sobravam.
    /// </summary>
    private const byte BitDeitado = 0x04;

    /// <summary>
    /// ESTE CORPO ESTA CORRENDO -- e nao andando depressa.
    ///
    /// ============================ POR QUE ISTO NAO SE DEDUZ ============================
    /// O cliente deduzia: media a distancia entre dois snapshots e chamava de corrida tudo acima
    /// de `BaseSpeedPx * SpeedTolerance`. A conta compara com a velocidade BASE do jogo, e nao
    /// com a velocidade DESTE personagem -- que sai do `Espeed` dele e cresce a vida inteira.
    /// Resultado: qualquer um com velocidade alta deixava rastro de corrida ANDANDO, e o dono viu
    /// exatamente isso ("andar mesmo sem apertar shift tava deixando rastro").
    ///
    /// Nao havia como consertar a deducao sem mandar tambem a velocidade do personagem -- que sao
    /// quatro bytes pra dizer o que um bit diz. E correr, aqui, nao e uma leitura de velocidade:
    /// e uma DECISAO que o servidor concede (`GameServer.PodeCorrer`, que cobra Ki por segundo).
    /// O dado existe, e autoritativo, e agora viaja.
    /// ===================================================================================
    /// </summary>
    private const byte BitCorrendo = 0x08;

    /// <summary>
    /// ESTE CORPO ESTA VOANDO -- e o portao do byte de altitude.
    ///
    /// A altura NAO vai sempre. Ela so interessa a quem esta no ar, e quem esta no ar e a minoria
    /// em qualquer instante: cobrar um byte por corpo por snapshot pra dizer "zero" a vida inteira
    /// seria pagar por todo mundo o preco de poucos. Com o bit, quem anda no chao continua custando
    /// exatamente o que custava, e o byte extra so aparece quando ha altura pra contar.
    /// </summary>
    private const byte BitVoando = 0x10;

    /// <summary>
    /// ============================ ESTE CORPO NAO OBEDECE MAIS O DONO ============================
    /// O servidor esta dirigindo (o clone da mente, a fera solta -- qualquer corpo com `Cerebro`).
    ///
    /// POR QUE PRECISOU VIAJAR. Pros corpos ALHEIOS nao precisava: o cliente ja desenha todo mundo
    /// pelo que chega no snapshot, entao o clone e o macaco dos OUTROS sempre andaram animados. O
    /// buraco era o corpo PROPRIO: `World.AoReceberSnapshot` descarta o proprio estado (posicao e
    /// direcao sao previsao local) e quem escolhe a pose e o `LocalPlayer`, medindo o passo que o
    /// TECLADO deu. Quando o servidor passa a dirigir, o teclado nao da passo nenhum -- a posicao
    /// andava e a animacao ficava em `default_<dir>`. E o "sai deslizando" que o dono viu.
    ///
    /// Com este bit o corpo local sabe que virou passageiro e passa a se desenhar pelo que o
    /// servidor manda, como qualquer observador ja fazia.
    ///
    /// POR QUE NO SNAPSHOT E NAO NA FICHA: e ESTADO CONTINUO, reafirmado 30x/s. No quadro em que o
    /// servidor parar de dizer, o cliente esta livre -- nao ha como isto virar a trava permanente
    /// que ja travou jogador neste projeto (ver o portao global no `LocalPlayer`). E como e por
    /// CORPO, ele tambem descreve a fera dos outros de graca.
    /// ============================================================================================
    /// </summary>
    private const byte BitSemRedeas = 0x20;

    /// <summary>
    /// ESTE CORPO ESTA DENTRO DE UMA NAVE -- e por isso ela e desenhada em cima dele.
    ///
    /// ============================ POR QUE UM BIT DE SNAPSHOT E NAO UM PACOTE ============================
    /// A nave PARADA viaja no <see cref="S2C.Construcoes"/>, que e o canal certo pra ela: objeto no
    /// chao, confiavel, so quando muda. A nave PILOTADA nao esta no chao -- ela anda 30 vezes por
    /// segundo, colada num corpo. Manda-la por aquele canal seria reenviar a lista inteira de
    /// construcoes da zona a cada quadro; manda-la num opcode proprio seria um segundo snapshot com
    /// a mesma posicao que ja esta sendo enviada logo ali.
    ///
    /// Um bit resolve porque a posicao ja viaja: o cliente pendura o sprite do pod no corpo que
    /// disse "estou pilotando" (ver `World.MarcarNaNave`), e o DM faz literalmente isso -- o
    /// `verb/Use` copia `loc = locate(pilot.x,pilot.y,pilot.z)` cinco vezes por segundo
    /// (`PlanetTech.dm:140-144`).
    ///
    /// E ELE CABIA: o segundo byte de flags nasceu "com um bit usado e sete livres" (ver
    /// <see cref="Carregando"/>) e ainda tinha dois. Ver alguem passar dentro de uma nave e
    /// informacao do MUNDO, como ver alguem voar -- nao e ficha pessoal.
    /// ================================================================================================
    /// </summary>
    private const byte BitPilotando = 0x40;

    /// <summary>
    /// A NAVE QUE ELE PILOTA E A GRANDE (a Capital Ship), e nao um pod.
    ///
    /// ============================ UM BIT PRA ESCOLHER UM SPRITE ============================
    /// O cliente pendura o desenho da nave no corpo que disse "estou pilotando"
    /// (`World.MarcarNaNave`), e ate a camada 2 so havia um desenho possivel. Agora ha dois -- e
    /// eles nao sao parecidos: a Spacepod e uma capsula de um tile, a Capital Ship tem 128x138 px
    /// (`pixel_x = -48` no `construcoes.json`, vindo do `ShipVessel.dm:74`). Desenhar a capsula
    /// pequena em cima de quem pilota a grande faria a nave de dois milhoes de zeni parecer um pod.
    ///
    /// A ALTERNATIVA seria mandar o CAMINHO DA ARTE, e ela e cara do jeito errado: o snapshot e o
    /// unico pacote que sai 30 vezes por segundo por corpo, e uma string por entidade nele seria
    /// pagar por quadro uma informacao que muda uma vez por embarque.
    ///
    /// ============================ ESTE ERA O ULTIMO BIT LIVRE ============================
    /// O segundo byte de flags nasceu com um bit usado e sete livres (ver <see cref="Carregando"/>);
    /// com este ele fecha. O PROXIMO estado de mundo que precisar viajar no snapshot nao tem onde
    /// entrar, e a saida honesta nao e espremer -- e um terceiro byte, pago so por quem o usa (o
    /// `Altitude` ja e opcional assim: ele so vai no fio quando `Voando` esta ligado).
    /// ==================================================================================
    /// </summary>
    private const byte BitNaveGrande = 0x80;

    /// <summary>A nave em cima dele e a Capital Ship. So faz sentido com <see cref="Pilotando"/>.</summary>
    public bool NaveGrande;

    // =====================================================================
    // O TERCEIRO BYTE -- o que este corpo esta FAZENDO, pra quem esbarra nele
    // =====================================================================
    /// <summary>
    /// ============================ ESTE CORPO ESTA OCUPADO? -- E COM O QUE? ============================
    /// A resposta do <see cref="Jandirus.Core.World.CorpoOcupado"/>, ja calculada pelo servidor. Ela e o
    /// que faz um corpo que esta BATENDO (ou guardando, carregando, canalizando, agarrando...) parar
    /// tambem quem voa -- ver `ClasseDeCorpo.Bloqueia`. E o pedido do dono: *"faca com q n de pra
    /// empurar npcs ou outros players ao andar contra eles enquando eles batem ou fazem outra coisa"*.
    ///
    /// ============================ POR QUE VIAJA A RESPOSTA, E NAO OS SINAIS ============================
    /// A tentacao era deduzir no cliente: <see cref="Pose"/> ja diz Atacando/Canalizando/Treinando/
    /// Meditando/Nocauteado e o bit <see cref="Carregando"/> diz a tecla C. Sao SEIS dos dez estados --
    /// e os quatro que faltam (guarda, agarrao, embate, cinematica) nao tem bit nenhum no fio.
    ///
    /// Deduzir os seis e mandar os quatro seria escrever a lista DUAS vezes, uma em cada ponta, e o
    /// dia em que um estado novo entrasse so numa delas o sintoma seria "so acontece com os outros".
    /// Aqui a lista existe num lugar so (o `CorpoOcupado`), o servidor a resolve uma vez por corpo por
    /// tique e o cliente **le a resposta**.
    ///
    /// ============================ E POR QUE UM BYTE INTEIRO, TODO TIQUE ============================
    /// Os dois bytes de flags acabaram, e o comentario do <see cref="BitNaveGrande"/> ja tinha escrito
    /// o que fazer quando isso acontecesse: *"a saida honesta nao e espremer -- e um terceiro byte,
    /// pago so por quem o usa"*. **Este e aquele terceiro byte, e ele NAO consegue ser opcional**, e a
    /// razao merece estar escrita: os dois opcionais que existem (<see cref="Altitude"/> e
    /// <see cref="Canal"/>) sao portados por um bit que ja viajava. Aqui nao sobrou bit nenhum pra
    /// servir de porta -- e uma porta que dissesse "estou ocupado" ja seria a informacao inteira.
    ///
    /// Custo: 1 byte por corpo por tique, ~7% do <see cref="EntityState"/>, e ele carrega 10 estados
    /// nos 4 bits de baixo com 4 bits e seis valores livres pro proximo. A alternativa -- perguntar ao
    /// servidor a cada esbarrao -- nao existe: o andador precisa PARAR no quadro, e nao um `ping`
    /// depois (parar so no servidor seria correcao em jogo honesto, o corpo tremendo).
    /// ==============================================================================================
    /// </summary>
    public Jandirus.Core.World.Ocupacao Ocupacao;

    /// <summary>
    /// Os 4 bits de baixo do terceiro byte. Os 4 de cima ficam livres -- e e onde o proximo estado de
    /// mundo entra, em vez de espremer os dois primeiros bytes (ver <see cref="Ocupacao"/>).
    ///
    /// ============================ (2026-10-17) E O 15 E A PORTA DA OCUPACAO ESTENDIDA ============================
    /// Os dezesseis valores encheram com a vitima secando da execucao do bio (`Ocupacao.Secando`), e o grito do desabafo
    /// do Lendario chegou logo depois. Em vez de um byte a mais por corpo por tique, o valor 15 nos 4 bits diz "o valor de
    /// verdade vem num byte no FIM do pacote" -- e so quem esta num estado de 15 pra cima paga esse byte. A leitura e a
    /// mesma ordem da escrita: o byte estendido e o ultimo.
    /// ==============================================================================================================
    /// </summary>
    private const byte MascaraDaOcupacao = 0x0F;

    // (Ensaio 480) Os valores da ocupacao cabem em sete bits. A guarda usa o oitavo apenas no byte estendido.
    private const byte BitDaGuarda = 0x80;

    /// <summary>
    /// ESTE CORPO ESTA DE KAIO-KEN -- o primeiro dos 4 bits de cima do terceiro byte, que o comentario
    /// logo acima guardava pra "o proximo estado de mundo".
    ///
    /// E estado de MUNDO e nao efeito de um instante: a aura vermelha fica acesa enquanto o buff durar
    /// (`kaioken.dm:168-169`), e quem chega na cena no meio precisa ve-la. Um `S2C.Efeito` com prazo
    /// serviria pro estouro e mentiria pra quem entrou depois; o bit do snapshot nao tem "depois".
    /// </summary>
    public bool Kaioken;

    private const byte BitKaioken = 0x10;

    /// <summary>
    /// ESTE CORPO ESTA REUNINDO ENERGIA -- o ESTADO da tecla C (`ServerPlayer.Carregando`), no segundo dos 4
    /// bits de cima do terceiro byte.
    ///
    /// ============================ NAO E O `Carregando`, E A DIFERENCA TEM CASO REAL ============================
    /// Aquele e o VISUAL: a aura, que so acende em quem tem controle de ki (`canPower`) e apaga enquanto o
    /// corpo anda. Este e o estado -- o mesmo campo que liga o zumbido de quem carrega (`MandarEfeito(pl,
    /// "carregando", ...)`). O zumbido dos OUTROS era ligado no bit da aura, e por isso quem so tinha Ki
    /// Unlocked (todo personagem novo) se ouvia carregando e era mudo pra todo mundo em volta: o item 5a do
    /// playtest de 2026-10-10. No original o laco do `aurapowered.wav` segue o `poweruprunning` de QUALQUER
    /// mob a vista (`Sound.dm:72-73`), e o `poweruprunning` fica fora do gate do `canPower`
    /// (`Meditate.dm:193`).
    ///
    /// E POR QUE UM BIT, se a <see cref="Ocupacao"/> ja tem um `ReunindoKi` que sai do mesmo campo: aquela e
    /// uma lista de PRIORIDADE (nocaute, embate, cinematica e canal de ki vencem), feita pra dizer o que barra
    /// o passo. O zumbido de quem carrega NAO para numa cinematica; ligado na ocupacao, o dos outros pararia.
    /// ==========================================================================================================
    /// </summary>
    public bool Reunindo;

    private const byte BitReunindo = 0x20;

    /// <summary>
    /// O CHAO TREME EM VOLTA DESTE CORPO: ele segura o C com o Ki acima de 120% -- o terceiro dos 4 bits de
    /// cima. Quem decide e o servidor (`CargaDeKi.TremeOChao`; o Ki alheio nao viaja), e cada cliente sacode a
    /// PROPRIA camera pela distancia ate este corpo (`CargaDeKi.PesoDoTremor`). Vale pro corpo de quem carrega
    /// tambem: e o unico caminho por onde ele sente o proprio tremor.
    ///
    /// ESTADO E NAO EVENTO, pelo motivo do <see cref="Kaioken"/>: quem chega no meio ja sente, e o tremor para
    /// pra todo mundo no snapshot seguinte ao de ele soltar a tecla.
    ///
    /// SOBRA UM BIT NESTE BYTE (0x80), e ele e o ultimo do snapshot: o proximo estado de mundo que precisar
    /// viajar deve gasta-lo como PORTA de um quarto byte (pago so por quem o usa, como a altitude), e nao como
    /// mais um estado.
    /// </summary>
    public bool CargaAlta;

    private const byte BitCargaAlta = 0x40;

    /// <summary>
    /// **QUEM ME LEVA NO COLO** (o id de quem me carrega), ou zero. So no agarrao de CARREGAR.
    ///
    /// ============================ POR QUE ISTO VIAJA (dono, 2026-10-13) ============================
    /// *"quando eu agarro um jogador e ando com ele agarrado, ele n vem junto comigo, ele fica um pouco atrasado
    /// no movimento"*. No servidor os dois corpos estao no MESMO ponto, todo tique (`LevarNoColo`). Na tela nao:
    /// o meu corpo e desenhado pela previsao local, sem atraso, e o do outro pela interpolacao de snapshots, um
    /// decimo de segundo pra tras -- quanto mais rapido se anda, mais ele fica pra tras. Sabendo quem leva quem, o
    /// cliente desenha o carregado NO PONTO em que o carregador esta desenhado (`RemotePlayer.Carregador`,
    /// `LocalPlayer.ReceberCarregador`), e os dois andam juntos em qualquer tela.
    ///
    /// E O ULTIMO BIT DO TERCEIRO BYTE, gasto como PORTA (como o comentario do <see cref="CargaAlta"/> pediu): o
    /// inteiro so vai no fio pra quem esta no colo de alguem -- zero byte pra todo o resto do mundo.
    /// ===============================================================================================
    /// </summary>
    public int LevadoPor;

    private const byte BitLevado = 0x80;

    // =====================================================================
    // O CANAL DE KI -- um byte OPCIONAL, e so pra quem esta com um raio na mao
    // =====================================================================
    /// <summary>
    /// A FASE E O DESENHO DA CARGA DE QUEM ESTA CANALIZANDO KI. **So vai no fio quando
    /// <see cref="Pose"/> e <see cref="Protocol.Pose.Canalizando"/>.**
    ///
    /// ============================ POR QUE UM BYTE, E POR QUE OPCIONAL ============================
    /// Os dois bytes de flags acabaram (ver <see cref="BitNaveGrande"/> logo acima, que fechou o
    /// segundo), e o <see cref="Protocol.Pose"/> fechou com o `Canalizando`. Este e o "terceiro
    /// byte" que aquele comentario propoe -- e ele foi cobrado como aquele comentario manda: **pago
    /// so por quem o usa**, exatamente como o <see cref="Altitude"/>, que so viaja com `Voando`
    /// ligado.
    ///
    /// CUSTO REAL: 1 byte por corpo QUE ESTA CANALIZANDO por tique. Numa zona com 151 habitantes e
    /// ninguem atirando, custa ZERO -- que e o caso normal. Um raio de pe custa 30 B/s.
    ///
    /// ============================ E POR QUE ELE NAO PODIA SER DERIVADO ============================
    /// A tentacao foi deduzir a fase do que ja viaja. Nao da, e as duas tentativas falham por razoes
    /// diferentes, entao ficam escritas:
    ///
    ///   * PELO PROJETIL: o <see cref="ProjetilState"/> do snapshot nao carrega DONO (so id, posicao,
    ///     tipo e cauda), e o dono so vai no `NascimentoDeProjetil`, uma vez. Pior: as duas pontas da
    ///     janela nao batem -- a CARGA acontece antes de o projetil existir, e fechar o canal **nao
    ///     mata o raio** (`FecharCanal` so para de alimenta-lo). A pose ficaria pendurada depois de o
    ///     jogador soltar, que e o defeito ao contrario.
    ///
    ///   * PELO `Moving`: quem canaliza tem `Moving` sempre falso (o `PodeMexerOCorpo` recusa o
    ///     passo), entao o bit estaria "livre" enquanto esta pose vale. Isso e espremer: seria um
    ///     segundo significado escondido num campo cujo nome diz outra coisa, e a primeira pessoa a
    ///     deixar um corpo canalizar andando (uma investida? um arrasto?) quebraria o desenho sem
    ///     nada apontando pra ca.
    /// ==========================================================================================
    /// </summary>
    public byte Canal;

    /// <summary>O raio JA ESTA SAINDO da mao (o `beaming` do DM). Falso = ainda reunindo (`charging`).</summary>
    public bool CanalAtirando
    {
        get => (Canal & 0x01) != 0;
        set => Canal = (byte)(value ? Canal | 0x01 : Canal & ~0x01);
    }

    /// <summary>
    /// QUAL DOS NOVE DESENHOS DE `BlastCharges` este corpo acende -- o `ChargeState` do DM
    /// (`mobhandler.dm:7`). De 1 a 9; zero quer dizer "nao mandado". Ver `ArteDeProjetil.CargaDeRaio`.
    ///
    /// Cabe nos 4 bits de cima porque 9 cabe em 4 bits. Ele viaja mesmo na fase de TIRO (em que
    /// ninguem o desenha) porque tira-lo de la nao economizaria byte nenhum -- o byte ja esta no
    /// pacote -- e custaria um caso especial em duas pontas.
    /// </summary>
    public int CargaDoCanal
    {
        get => (Canal >> 1) & 0x0F;
        set => Canal = (byte)((Canal & ~0x1E) | ((value & 0x0F) << 1));
    }

    /// <summary>
    /// ISTO E SO A POSE DE TIRO, SEM CANAL NENHUM -- o `ServerPlayer.GestoAte`: o sopro do Kiai e, desde
    /// 2026-10-13, toda bola de ki (`GameServer.FazerAPoseDeTiro`). O sexto bit do byte do canal.
    ///
    /// ============================ POR QUE ELE PRECISOU EXISTIR ============================
    /// O gesto viaja como "canal atirando" (e a mesma pose `blast` do desenho), e o cliente plantava o PROPRIO
    /// corpo sempre que o snapshot dizia `Canalizando` -- o raio na mao prende os pes (`LocalPlayer.PorQueNaoAnda`).
    /// No servidor o gesto nunca prendeu ninguem (`GestoAte` nao entra no `PodeMexerOCorpo`). Com meio segundo de
    /// Kiai a diferenca passava; com a pose em toda bola, quem atirasse correndo ficaria travado na propria tela a
    /// cada tiro. O bit diz ao dono do corpo qual dos dois e.
    /// =======================================================================================
    /// </summary>
    public bool CanalSoDePose
    {
        get => (Canal & 0x20) != 0;
        set => Canal = (byte)(value ? Canal | 0x20 : Canal & ~0x20);
    }

    /// <summary>
    /// (2026-10-19) A CARGA DO SHATTERING THE LIMIT: a bola que se junta na mao sai VERMELHA (`Passivas.CorDoLimite`), como o raio que vai
    /// sair dela -- o dono: a carga tambem. O 2x e decidido no comeco da carga (`CanalDeKi.Limite`), entao o bit ja vale no primeiro
    /// snapshot do canal. O setimo bit do byte do canal.
    /// </summary>
    public bool CanalDoLimite
    {
        get => (Canal & 0x40) != 0;
        set => Canal = (byte)(value ? Canal | 0x40 : Canal & ~0x40);
    }

    public void Write(NetDataWriter w)
    {
        w.Put(Id);
        w.PutVec(Pos);
        w.Put(unchecked((byte)IdadeMs));   // ha quanto tempo `Pos` valia -- ver o campo
        // direcao (2 bits) + pose (3 bits) + "andando" (1 bit) no MESMO byte
        w.Put((byte)((Facing & 0x03) | ((byte)Pose & 0x07) << 2
                   | (Rabo ? 0x20 : 0x00) | (Oculto ? 0x40 : 0x00)
                   | (Moving ? 0x80 : 0x00)));
        w.Put((byte)((Carregando ? BitCarregando : 0) | (Sobrecarregado ? BitSobrecarregado : 0)
                   | (Deitado ? BitDeitado : 0) | (Correndo ? BitCorrendo : 0)
                   | (Voando ? BitVoando : 0) | (SemRedeas ? BitSemRedeas : 0)
                   | (Pilotando ? BitPilotando : 0)
                   | (NaveGrande ? BitNaveGrande : 0)));
        // O TERCEIRO BYTE: o que este corpo esta FAZENDO. Ver `Ocupacao` -- ele e o unico do pacote
        // que nao e opcional porque nao sobrou bit nenhum pra servir de porta.
        byte ocupacao = (byte)Ocupacao;
        if (Pose == Protocol.Pose.Bloqueando) ocupacao |= BitDaGuarda;
        bool estendida = ocupacao >= MascaraDaOcupacao;   // (2026-10-17) a porta: o valor de verdade vai no fim
        w.Put((byte)((estendida ? MascaraDaOcupacao : ocupacao) | (Kaioken ? BitKaioken : 0)
                   | (Reunindo ? BitReunindo : 0) | (CargaAlta ? BitCargaAlta : 0)
                   | (LevadoPor != 0 ? BitLevado : 0)));
        if (Voando) w.Put(Jandirus.Core.World.Voo.ParaByte(Altitude));
        // O BYTE DO CANAL, e so pra quem esta canalizando -- ver `Canal`. A ORDEM importa e e a
        // mesma na leitura: altitude primeiro (ela e a mais antiga), canal depois.
        if (Pose == Protocol.Pose.Canalizando) w.Put(Canal);
        // ...E POR ULTIMO QUEM ME LEVA NO COLO, so pra quem esta no colo de alguem -- ver `LevadoPor`.
        if (LevadoPor != 0) w.Put(LevadoPor);
        // (2026-10-17) ...E A OCUPACAO ESTENDIDA, so pra quem esta num estado de 15 pra cima -- ver `MascaraDaOcupacao`.
        if (estendida) w.Put(ocupacao);
    }

    public static EntityState Read(NetDataReader r)
    {
        var e = new EntityState { Id = r.GetInt(), Pos = r.GetVec(), IdadeMs = unchecked((sbyte)r.GetByte()) };
        byte flags = r.GetByte();
        e.Facing = (byte)(flags & 0x03);
        e.Pose = (Protocol.Pose)((flags >> 2) & 0x07);
        e.Rabo = (flags & 0x20) != 0;
        e.Oculto = (flags & 0x40) != 0;
        e.Moving = (flags & 0x80) != 0;
        byte flags2 = r.GetByte();
        e.Carregando = (flags2 & BitCarregando) != 0;
        e.Sobrecarregado = (flags2 & BitSobrecarregado) != 0;
        e.Deitado = (flags2 & BitDeitado) != 0;
        e.Correndo = (flags2 & BitCorrendo) != 0;
        e.Voando = (flags2 & BitVoando) != 0;
        e.SemRedeas = (flags2 & BitSemRedeas) != 0;
        e.Pilotando = (flags2 & BitPilotando) != 0;
        e.NaveGrande = (flags2 & BitNaveGrande) != 0;
        // A ORDEM E A MESMA DA ESCRITA: ocupacao, altitude, canal. Um valor que este binario nao
        // conhece vira `Livre` em vez de virar estado inventado -- ver `CorpoOcupado.DeByte`.
        byte terceiro = r.GetByte();
        byte ocupacao = (byte)(terceiro & MascaraDaOcupacao);
        e.Kaioken = (terceiro & BitKaioken) != 0;
        e.Reunindo = (terceiro & BitReunindo) != 0;
        e.CargaAlta = (terceiro & BitCargaAlta) != 0;
        if (e.Voando) e.Altitude = Jandirus.Core.World.Voo.DeByte(r.GetByte());
        if (e.Pose == Protocol.Pose.Canalizando) e.Canal = r.GetByte();
        if ((terceiro & BitLevado) != 0) e.LevadoPor = r.GetInt();
        // (2026-10-17) A PORTA DA OCUPACAO ESTENDIDA: com 15 nos 4 bits, o valor de verdade e o ultimo byte -- ver `MascaraDaOcupacao`.
        if (ocupacao == MascaraDaOcupacao) ocupacao = r.GetByte();
        if (e.Pose == Protocol.Pose.Normal && (ocupacao & BitDaGuarda) != 0)
        {
            byte original = (byte)(ocupacao & ~BitDaGuarda);
            if ((byte)Jandirus.Core.World.CorpoOcupado.DeByte(original) == original)
            {
                e.Pose = Protocol.Pose.Bloqueando;
                ocupacao = original;
            }
        }
        e.Ocupacao = Jandirus.Core.World.CorpoOcupado.DeByte(ocupacao);
        return e;
    }
}

/// <summary>
/// O DESLOCAMENTO ENTRE DOIS RELOGIOS MONOTONICOS, estimado pelo EXTREMO NUMA JANELA.
///
/// ============================ O PROBLEMA QUE ELE RESOLVE ============================
/// Cada ponta tem o seu relogio de quadro (ver "os relogios do fio" em <see cref="Protocol"/>), e
/// os dois nasceram em zero em horas diferentes e andam com derivas diferentes. Pra carimbar uma
/// posicao do cliente na hora do servidor (e pra o cliente saber que horas sao no servidor), e
/// preciso um numero so: `outro = meu + deslocamento`.
///
/// A amostra que se tem e `diferenca = hora-de-chegada-no-meu-relogio - hora-de-envio-no-relogio-dele`
/// (ou o contrario), e ela vale `deslocamento + latencia-de-uma-via + jitter`. A latencia e o
/// jitter nunca sao negativos, entao o EXTREMO das amostras (o MINIMO quando se subtrai o relogio
/// dele do meu; o MAXIMO quando e o contrario) e a melhor estimativa do deslocamento puro: e a
/// amostra do pacote que passou mais rapido.
///
/// ============================ POR QUE EM JANELA, E POR QUE DUAS ============================
/// Um extremo pra vida toda nunca esquece: se a rota piorar, o deslocamento fica preso num
/// pacote de meia hora atras. Duas janelas de <see cref="_janelaMs"/> (a que enche e a que
/// acabou de fechar) dao um extremo sobre os ultimos 2 a 4 segundos, em O(1) e sem lista: a
/// deriva dos dois cristais (partes por milhao) nao chega a 1 ms nesse tempo.
///
/// E O SALTO ZERA TUDO: uma amostra a mais de <see cref="SaltoMs"/> do extremo, pra QUALQUER lado,
/// nao e latencia -- e OUTRO relogio (o servidor reiniciou, o cliente reconectou noutro, o contador
/// de 32 bits deu a volta, o processo ficou suspenso um segundo). Sem isto o cliente ficaria ate
/// 4 s desenhando com um deslocamento de um servidor que ja nao existe -- e, no sentido "a favor"
/// do extremo, o valor aplicado levaria minutos deslizando ate a hora nova.
/// ====================================================================================
/// </summary>
public sealed class DeslocamentoDeRelogio
{
    private readonly bool _maximo;
    private readonly long _janelaMs;
    private long _atual, _anterior, _viraEm;
    private bool _temAtual, _temAnterior;

    /// <summary>Uma amostra a mais do que isto do extremo, pra qualquer lado, reinicia a estimativa.</summary>
    public const long SaltoMs = 1000;

    /// <summary>
    /// Acima disto o valor aplicado nao desliza: CRAVA. Um flip de quadro tem 17 ms e uma troca de
    /// rota algumas dezenas; cem ms de diferenca so aparecem depois de um salto (ver
    /// <see cref="SaltoMs"/>) ou de um engasgo longo, e ai deslizar a 2% levaria segundos com a hora
    /// traduzida errada em bloco -- pior do que o unico tranco que a cravada custa.
    /// </summary>
    public const double DeslizeMaximoMs = 100;

    /// <summary>
    /// ============================ O VALOR APLICADO DESLIZA; O EXTREMO SALTA ============================
    /// Numa rede local (e no proprio host) a entrega e QUANTIZADA pelo quadro de quem recebe: o pacote
    /// e lido no `PollEvents` do quadro em que chegou ou do seguinte, entao a amostra vale ora ~0
    /// ora ~17 ms, e o extremo em janela FLIPA entre os dois toda vez que uma janela vence. Aplicado
    /// cru, cada flip desloca a hora traduzida em 17 ms de uma vez -- um trecho da linha do tempo com
    /// metade (ou o dobro) da duracao, ou seja o proprio micro teleporte, agora fabricado pelo
    /// estimador. Medido na bancada de dois processos: 10 saltos em 30 s de corpo, todos nos flips.
    ///
    /// O valor que se APLICA anda no maximo <see cref="TaxaDeDeslize"/> do tempo real por chamada:
    /// 17 ms levam ~0,85 s, e nesse tempo o corpo anda 2% mais devagar ou mais depressa -- que
    /// ninguem ve. A deriva dos cristais (partes por milhao) e milhares de vezes mais lenta que isso.
    /// Depois de um <see cref="Zerar"/> (salto de relogio) o valor aplicado renasce no extremo novo.
    /// ================================================================================================
    /// </summary>
    public const double TaxaDeDeslize = 0.02;

    private double _suave;
    private long _suaveEm;
    private bool _suaveVivo;

    /// <summary>O valor APLICADO, aproximado de <see cref="Valor"/> a <see cref="TaxaDeDeslize"/> do tempo passado desde a ultima chamada.</summary>
    public double Deslizar(long agoraMs)
    {
        if (!Estimado) return 0;
        if (!_suaveVivo)
        {
            _suave = Valor;
            _suaveEm = agoraMs;
            _suaveVivo = true;
            return _suave;
        }
        double passo = Math.Max(0, agoraMs - _suaveEm) * TaxaDeDeslize;
        _suaveEm = agoraMs;
        double falta = Valor - _suave;
        _suave = Math.Abs(falta) > DeslizeMaximoMs ? Valor : _suave + Math.Clamp(falta, -passo, passo);
        return _suave;
    }

    /// <param name="maximo">`true` = o deslocamento e o MAIOR das amostras; `false` = o MENOR.</param>
    /// <param name="janelaMs">Largura de cada uma das duas janelas.</param>
    public DeslocamentoDeRelogio(bool maximo, long janelaMs) { _maximo = maximo; _janelaMs = janelaMs; }

    /// <summary>Ja houve alguma amostra? Antes disso <see cref="Valor"/> e zero e nao quer dizer nada.</summary>
    public bool Estimado => _temAtual || _temAnterior;

    /// <summary>O deslocamento estimado: o extremo das duas janelas.</summary>
    public long Valor
    {
        get
        {
            if (_temAtual && _temAnterior) return _maximo ? Math.Max(_atual, _anterior) : Math.Min(_atual, _anterior);
            if (_temAtual) return _atual;
            return _temAnterior ? _anterior : 0;
        }
    }

    /// <param name="diferenca">A amostra crua (ver o cabecalho).</param>
    /// <param name="agoraMs">O MEU relogio agora -- so pra saber quando a janela vira.</param>
    public void Amostrar(long diferenca, long agoraMs)
    {
        if (Estimado && Math.Abs(diferenca - Valor) > SaltoMs) Zerar();

        if (!_temAtual)
        {
            _atual = diferenca;
            _temAtual = true;
            _viraEm = agoraMs + _janelaMs;
            return;
        }

        _atual = _maximo ? Math.Max(_atual, diferenca) : Math.Min(_atual, diferenca);
        if (agoraMs < _viraEm) return;

        // A JANELA VIROU: a que enchia passa a ser a anterior, e a nova nasce com esta amostra.
        _anterior = _atual;
        _temAnterior = true;
        _atual = diferenca;
        _viraEm = agoraMs + _janelaMs;
    }

    public void Zerar() { _temAtual = _temAnterior = false; _suaveVivo = false; }
}

/// <summary>
/// UM ATAQUE DE KI VIVO, dentro do snapshot -- o segundo bloco, depois dos corpos.
///
/// ============================ POR QUE ELE NAO E UM `EntityState` ============================
/// A tentacao era obvia: o snapshot ja carrega entidades, bastaria um valor novo de `Pose`. So que
/// o <see cref="EntityState"/> descreve CORPO -- rabo, oculto, carregando, sobrecarregado,
/// deitado, correndo, voando, sem-redeas: oito bits que um raio nunca vai ter --, e um projetil
/// precisa de duas coisas que corpo nenhum precisa: a COR (cada um pinta o seu ki) e o FIM DO
/// RASTRO (um beam e um segmento, nao um ponto). Enfiar os dois num campo de corpo faria todo corpo
/// da zona pagar por eles.
///
/// Sao 15 bytes por bola e 23 por raio, e so quando ha tiro no ar. Uma zona em paz escreve o
/// contador zero: DOIS bytes.
/// ===========================================================================================
/// </summary>
public struct ProjetilState
{
    public int Id;

    /// <summary>A CABECA -- a unica parte que acerta, e por isso a unica posicao autoritativa.</summary>
    public Vec2 Pos;

    /// <summary>O tipo (`Core.Combat.TipoDeProjetil`) nos dois bits baixos.</summary>
    public byte Tipo;

    /// <summary>
    /// O FIM DO RASTRO. So viaja pro <c>Beam</c> -- ver <see cref="BitTemCauda"/>. Uma bola nao tem
    /// rastro, e mandar oito bytes de "igual a cabeca" pra cada bola no ar seria pagar o preco do
    /// raio em todo tiro.
    /// </summary>
    public Vec2 Cauda;

    /// <summary>
    /// O RAIO NINGUEM ALIMENTA MAIS (o dono soltou, a parte de la de um corte, o ataque devolvido). O cliente
    /// fecha a ponta de tras em rabo, sem a bola da mao -- a mao so existe enquanto ha mao
    /// (`objects.dm:220-229`). Um bit, no byte de flags que ja existe.
    /// </summary>
    public bool Solto;

    /// <summary>
    /// QUEM ESTE RAIO ESTA LEVANDO (0 = ninguem). O cliente PRENDE a cabeca desenhada na frente do corpo
    /// desenhado dele: os dois sao desenhados em relogios diferentes (o corpo remoto ~100 ms no passado, o
    /// tiro ~45 ms), e sem a ancora a cabeca de quem arrasta corre 15 a 65 px a frente e e desenhada DENTRO
    /// de quem ela leva (2026-09-23). Quatro bytes, so enquanto ha arrasto.
    /// </summary>
    public int Arrasta;

    /// <summary>
    /// A PONTA DESTE RAIO ESTA PRENSADA NUMA DISPUTA de ki (`Projetil.EmEmbate`): contra outro feixe, ou
    /// contra as maos de quem segura o ataque na guarda.
    ///
    /// ============================ POR QUE ELE VIAJA, SE O EMBATE JA TEM PACOTE ============================
    /// O `S2C.Clash` e PESSOAL: so os dois que disputam recebem `Comecou`/`Placar`/`Acabou`. Quem assiste
    /// ganhava um `Baque` por segundo e mais nada -- nao havia como saber, olhando dois feixes
    /// encostados, que aquilo era uma disputa. E o dono pediu que o embate se VISSE. O que se ve e a
    /// ESTRELA do choque, e ela tem que aparecer pra todo mundo da zona -- quem tem o feixe e a zona inteira,
    /// entao e no feixe que o aviso viaja.
    ///
    /// Um bit, no byte de flags que ja existe, e so nos raios. O cliente acha o par sozinho (duas pontas
    /// prensadas que se tocam) e desenha a estrela do choque entre elas -- ver `World.TickDosChoquesDeKi`.
    /// (O feixe em si nao muda de desenho: isso chegou a ser feito e o dono dispensou.)
    /// ====================================================================================================
    /// </summary>
    public bool Prensado;

    /// <summary>
    /// A ESCALA DE AGORA DESTE RAIO, quando ela ja nao e a de nascenca (0 = e a de nascenca, a do `Nasceu`).
    ///
    /// ============================ O RAIO CRESCE COM O PODER DE QUEM O SEGURA (dono, 2026-10-08) ============================
    /// A escala viajava UMA vez, no nascimento, porque nao mudava. Agora um raio engrossa quando o dono se
    /// transforma ou acende um aumento de poder no meio dele (`Core.Combat.Projetil.CrescerComOPoder`), e o
    /// servidor ja encosta, disputa e corta pelo tamanho novo -- o desenho tem que acompanhar.
    ///
    /// ESTADO E NAO EVENTO: o tamanho sobe em rampa e desce quando o poder
    /// escorre, tique a tique. Um byte (a mesma escala de 1/20 do `Nasceu`,
    /// <see cref="Protocol.EscalaDeProjetilEmByte"/>), so nos raios e so enquanto ele esta fora do tamanho com
    /// que nasceu: um mundo sem ninguem crescendo no meio de um raio nao paga nada.
    /// ====================================================================================================================
    /// </summary>
    public float Escala;

    /// <summary>
    /// (v0.3.1) A BOLA AINDA NA MAO (`Core.Combat.Projetil.Inerte`): a Genkidama e a Death Ball se formando, o alvo de treino.
    ///
    /// ESTADO E NAO EVENTO, como o resto daqui: a Genkidama nasce na mao, renasce maior a cada pulso e SAI DA MAO no lancamento
    /// sem nascer de novo -- o unico jeito de a tela saber que ela saiu e o snapshot dizer. Quem le e a energia que chega nela
    /// (`ProjetilDesenhado.Inerte`; o dono, 2026-10-16: *"o efeito das particulas vindo deveriam so aparecer enquanto a
    /// genkidama carrega, quando lançar a genkidama essas particuals somem"*) e o som da saida que ela guardava
    /// (`World.AoMoverTiros`). Um bit, no byte de flags que ja existe, e pra todo tipo.
    /// </summary>
    public bool Inerte;

    private const byte MascaraDoTipo = 0x03;
    private const byte BitTemCauda = 0x04;
    private const byte BitSolto = 0x08;
    private const byte BitArrasta = 0x10;
    private const byte BitPrensado = 0x20;
    private const byte BitInerte = 0x40;
    private const byte BitEscala = 0x80;

    public void Write(NetDataWriter w)
    {
        w.Put(Id);
        w.PutVec(Pos);
        bool cauda = (Tipo & MascaraDoTipo) == (byte)Jandirus.Core.Combat.TipoDeProjetil.Beam;
        w.Put((byte)((Tipo & MascaraDoTipo) | (cauda ? BitTemCauda : 0) | (cauda && Solto ? BitSolto : 0)
                     | (cauda && Arrasta != 0 ? BitArrasta : 0) | (cauda && Prensado ? BitPrensado : 0)
                     | (cauda && Escala > 0f ? BitEscala : 0) | (Inerte ? BitInerte : 0)));
        if (cauda) w.PutVec(Cauda);
        if (cauda && Arrasta != 0) w.Put(Arrasta);
        if (cauda && Escala > 0f) w.Put(Protocol.EscalaDeProjetilEmByte(Escala));
    }

    public static ProjetilState Read(NetDataReader r)
    {
        var p = new ProjetilState { Id = r.GetInt(), Pos = r.GetVec() };
        byte flags = r.GetByte();
        p.Tipo = (byte)(flags & MascaraDoTipo);
        p.Cauda = (flags & BitTemCauda) != 0 ? r.GetVec() : p.Pos;
        p.Solto = (flags & BitSolto) != 0;
        p.Arrasta = (flags & BitArrasta) != 0 ? r.GetInt() : 0;
        p.Prensado = (flags & BitPrensado) != 0;
        p.Inerte = (flags & BitInerte) != 0;
        p.Escala = (flags & BitEscala) != 0 ? Protocol.DeEscalaDeProjetil(r.GetByte()) : 0f;
        return p;
    }
}

/// <summary>
/// UM TIRO ACABOU DE NASCER -- tudo que so e dito UMA vez, no canal confiavel.
///
/// ============================ POR QUE UM TIPO E NAO SEIS PARAMETROS ============================
/// O evento era `Action&lt;int, int, byte, Vec2&gt;` e crescer pra `&lt;int, int, byte, ushort, byte,
/// Vec2&gt;` poria DOIS pares de tipos iguais lado a lado (`int,int` e `byte,...,byte`): trocar dois
/// argumentos de posicao continuaria compilando e o defeito sairia como "o tiro do fulano tem a
/// arte do sicrano". Nomeando os campos, o compilador volta a ser quem confere.
///
/// NAO E `ProjetilState`, e nao pode ser: aquele e o estado CONTINUO, 30 Hz, e o que ele nao carrega
/// e exatamente o que este carrega -- ver o bloco de <see cref="Protocol.ProjetilSub.Nasceu"/>.
/// =========================================================================================
/// </summary>
public readonly record struct NascimentoDeProjetil(
    int Id,
    /// <summary>Quem atirou. E dele que sai a COR -- ela nunca viaja no pacote.</summary>
    int Dono,
    /// <summary>`Core.Combat.TipoDeProjetil`: como o tiro se comporta.</summary>
    byte Tipo,
    /// <summary>`Core.Combat.ArteDeKi`: com que estilo ele se desenha. Zero = nenhuma, sai no estilo neutro.</summary>
    ushort Arte,
    /// <summary>A escala do desenho, ja em multiplicador. Ver `Protocol.DeEscalaDeProjetil`.</summary>
    float Escala,
    /// <summary>
    /// A QUE ALTURA ELE VOA, em pixels de mundo -- a do dono no instante do disparo.
    ///
    /// Ela viaja AQUI e nao no <see cref="ProjetilState"/> porque nao muda depois do nascimento:
    /// e um byte por disparo em vez de um byte por tiro por tique. Sem ela o cliente desenhava
    /// todo tiro no plano do chao, e o feixe de quem estava voando alto nascia ate 160 px abaixo
    /// do proprio corpo -- na sombra.
    /// </summary>
    float Altitude,
    Vec2 Pos,
    /// <summary>
    /// NASCEU INVISIVEL -- o `A.invisibility = 1` da lamina de ar do Kiai (`Ki2.0/Kiai.dm:40`). Quem
    /// decide se DESENHA e o cliente, pela raca de quem olha (`Core.Combat.VisaoDoInvisivel`): o
    /// pacote e um so pra zona inteira, e recortar por destinatario custaria um buffer por jogador
    /// (a mesma escolha do `Oculto` do snapshot). Vai no FIM do pacote, como um bit de flags.
    /// </summary>
    bool Invisivel,
    /// <summary>
    /// COM QUE SOM ELE SAI -- `Core.Combat.SomDeKi`, decidido no servidor pela tecnica que atirou (o cliente so
    /// conhece o tipo e a arte). Zero = calado: o tiro de bancada, o pedaco que nasce de um corte.
    /// </summary>
    byte Som = 0,
    /// <summary>
    /// (v0.3.1) NASCEU NA MAO, e nao foi atirado: a Genkidama se formando e renascendo maior a cada pulso
    /// (`GameServer.Disparar`, `naMao`). O corpo nao faz o gesto de tiro, e o som da saida (`Som`) espera a bola SAIR -- o
    /// snapshot desligar o `ProjetilState.Inerte`. Bit 1 das flags do nascimento.
    /// </summary>
    bool NaMao = false,
    /// <summary>
    /// (2026-10-19) O RAIO DO SHATTERING THE LIMIT: o cliente o pinta de vermelho (`Passivas.CorDoLimite`) no lugar da cor do ki do
    /// dono -- ver `Core.Combat.Projetil.DoLimite`. Bit 2 das flags do nascimento.
    /// </summary>
    bool DoLimite = false);

/// <summary>
/// A SERIALIZACAO DE UMA TECNICA INVENTADA -- as duas pontas, no MESMO arquivo.
///
/// ============================ POR QUE AQUI E NAO EM CADA LADO ============================
/// O objeto que viaja e o proprio <see cref="TecnicaCustomizada"/> do `Core`: o cliente nao tem uma
/// cópia-de-tela do modelo, ele recebe o modelo. Faltava so a ordem dos bytes, e ela e o classico
/// lugar de divergir -- um campo novo escrito de um lado e nao lido do outro desalinha TUDO que vem
/// depois, e o sintoma aparece num campo que ninguem tocou.
///
/// Escrita e leitura coladas uma na outra sao a unica defesa barata: quem acrescentar um campo ve
/// as duas metades na mesma tela.
///
/// O CLIENTE RECEBER O MODELO NAO O DEIXA DECIDIR NADA: `Aplicar` nunca e chamado la (ver
/// `TelaDeTecnicas`), e o servidor devolve a mesa inteira depois de cada compra. O modelo viaja
/// porque e o que a TELA precisa MOSTRAR -- e mostrar `Gasto` calculado do lado errado e como um
/// jogo passa a discordar de si mesmo.
/// ====================================================================================
/// </summary>
public static class CustomWire
{
    private const byte BitDizGrito = 1 << 0;
    private const byte BitDizGritoDeCarga = 1 << 1;
    private const byte BitUsaStamina = 1 << 2;
    private const byte BitCarregavel = 1 << 3;
    private const byte BitInstantaneo = 1 << 4;
    private const byte BitCriada = 1 << 5;
    private const byte BitTeleguiado = 1 << 6;
    // (2026-10-13) A tecnica veio de um mestre: a tela a marca, e o cartao do aluno nao a oferece pra repassar.
    private const byte BitEnsinada = 1 << 7;

    public const int MaxNome = 32;
    public const int MaxDesc = 160;
    public const int MaxGrito = 48;

    public static void Escrever(NetDataWriter w, TecnicaCustomizada t)
    {
        w.Put((byte)t.Id);
        w.Put((byte)t.Tipo);
        w.Put(t.Nome);
        w.Put(t.Desc);
        w.Put(t.Grito);
        w.Put(t.GritoDeCarga);
        w.Put((byte)((t.DizGrito ? BitDizGrito : 0)
                   | (t.DizGritoDeCarga ? BitDizGritoDeCarga : 0)
                   | (t.UsaStamina ? BitUsaStamina : 0)
                   | (t.Carregavel ? BitCarregavel : 0)
                   | (t.Instantaneo ? BitInstantaneo : 0)
                   | (t.Criada ? BitCriada : 0)
                   | (t.Teleguiado ? BitTeleguiado : 0)
                   | (t.Ensinada ? BitEnsinada : 0)));
        w.Put((float)t.BaseDano);
        w.Put((float)t.CargaMinima);
        w.Put((float)t.CustoKi);
        w.Put((float)t.CustoStamina);
        w.Put((float)t.Velocidade);
        w.Put((float)t.Alcance);
        w.Put((float)t.DistanciaMod);
        // COM SINAL, e nao byte -- e agora e o LEITOR que faz esse valor caber. `Gasto` vive em 0..5
        // desde que o dono poz piso em zero (ver `TecnicaCustomizada.Gasto`), entao um byte bastaria;
        // o `short` fica porque um pacote velho ou adulterado PODE trazer negativo, e um byte sem
        // sinal transformaria -5 em 251 caladamente. Ver o `RestaurarGasto` do lado da leitura.
        w.Put((short)t.Gasto);

        // A ARTE ESCOLHIDA. Vai NO FIM, e nao junto do `Tipo` onde ficaria "organizada": o leitor e
        // o escritor deste struct sao lidos lado a lado e crescer pelo fim e o que mantem os dois
        // triviais de conferir. Ver `TecnicaCustomizada.Arte`.
        w.Put((ushort)t.Arte);
    }

    public static TecnicaCustomizada Ler(NetDataReader r)
    {
        var t = new TecnicaCustomizada
        {
            Id = r.GetByte(),
            Tipo = (Jandirus.Core.Combat.TipoDeProjetil)r.GetByte(),
            Nome = r.GetString(MaxNome),
            Desc = r.GetString(MaxDesc),
            Grito = r.GetString(MaxGrito),
            GritoDeCarga = r.GetString(MaxGrito),
        };
        byte f = r.GetByte();
        t.DizGrito = (f & BitDizGrito) != 0;
        t.DizGritoDeCarga = (f & BitDizGritoDeCarga) != 0;
        t.UsaStamina = (f & BitUsaStamina) != 0;
        t.Carregavel = (f & BitCarregavel) != 0;
        t.Instantaneo = (f & BitInstantaneo) != 0;
        t.Criada = (f & BitCriada) != 0;
        t.Teleguiado = (f & BitTeleguiado) != 0;
        t.Ensinada = (f & BitEnsinada) != 0;
        t.BaseDano = r.GetFloat();
        t.CargaMinima = r.GetFloat();
        t.CustoKi = r.GetFloat();
        t.CustoStamina = r.GetFloat();
        t.Velocidade = r.GetFloat();
        t.Alcance = r.GetFloat();
        t.DistanciaMod = r.GetFloat();
        // GRAMPEADO NA ENTRADA. `Gasto` nao tem `set` publico de proposito: quem compra passa pelo
        // funil do `Core`, e quem RECONSTROI (fio e disco) entra por aqui, que prende em 0..5. Um
        // save velho com saldo negativo -- legitimo antes do piso -- daria orcamento inflado se
        // entrasse cru.
        t.RestaurarGasto(r.GetShort());
        t.Arte = (Jandirus.Core.Combat.ArteDeKi)r.GetUShort();
        return t;
    }
}

/// <summary>
/// O CHAVEAMENTO NA TELA -- o retrato inteiro do torneio pra quem olha, no `S2C.Chave`.
///
/// ============================ INDICES, E NAO ASSINATURAS ============================
/// A chave do servidor conhece cada competidor pela ASSINATURA da conta (e por `npc:N` os NPCs). Isso
/// e do servidor: no fio vai a posicao de cada um na lista de competidores, e as lutas apontam por
/// indice (`-1` = ninguem). O cliente nunca ve assinatura alheia -- e o mesmo cuidado do `Sigilo`.
///
/// O QUE VIAJA ALEM DA CHAVE: `MinhaChave` (o meu indice, ou -1), `CorpoA`/`CorpoB` (os ids de
/// corpo de quem luta AGORA, pra camera do espectador achar os nodes) e `Centro` (a arena, pra
/// onde a camera olha quando ninguem esta lutando). `Fase` e o `FaseDoTorneio` do servidor: 0
/// inscricao, 1 preparando, 2 contagem, 3 luta, 4 intervalo.
///
/// Escrita e leitura coladas, como no `CustomWire`: quem acrescentar um campo ve as duas metades.
/// ====================================================================================
/// </summary>
public sealed class ChaveNaTela
{
    public const int MaxNome = 24;

    /// <summary>1 = a chave (nova ou atualizada); 2 = o torneio acabou (feche o que estiver aberto).</summary>
    public byte Aviso;
    /// <summary>1 Terra, 2 Outro Mundo.</summary>
    public byte Tipo;
    public byte Fase;
    public List<(string Nome, bool Npc)> Competidores = [];
    public List<(string Nome, List<(short A, short B, short Vencedor)> Lutas)> Rodadas = [];
    public byte RodadaAtual;
    public short MinhaChave = -1;
    public int CorpoA, CorpoB;
    public Vec2 Centro;

    private static string Curto(string s) => s.Length > MaxNome ? s[..MaxNome] : s;

    public void Escrever(NetDataWriter w)
    {
        w.Put(Aviso);
        w.Put(Tipo);
        w.Put(Fase);
        w.Put((byte)Math.Min(Competidores.Count, 255));
        foreach ((string nome, bool npc) in Competidores.Take(255)) { w.Put(Curto(nome)); w.Put(npc); }
        w.Put((byte)Math.Min(Rodadas.Count, 255));
        foreach ((string nome, List<(short A, short B, short Vencedor)> lutas) in Rodadas.Take(255))
        {
            w.Put(Curto(nome));
            w.Put((byte)Math.Min(lutas.Count, 255));
            foreach ((short a, short b, short v) in lutas.Take(255)) { w.Put(a); w.Put(b); w.Put(v); }
        }
        w.Put(RodadaAtual);
        w.Put(MinhaChave);
        w.Put(CorpoA);
        w.Put(CorpoB);
        w.PutVec(Centro);
    }

    public static ChaveNaTela Ler(NetDataReader r)
    {
        var c = new ChaveNaTela { Aviso = r.GetByte(), Tipo = r.GetByte(), Fase = r.GetByte() };
        int n = r.GetByte();
        for (int i = 0; i < n; i++) { string nome = r.GetString(MaxNome); bool npc = r.GetBool(); c.Competidores.Add((nome, npc)); }
        int rodadas = r.GetByte();
        for (int i = 0; i < rodadas; i++)
        {
            string nome = r.GetString(MaxNome);
            int lutas = r.GetByte();
            var lista = new List<(short A, short B, short Vencedor)>(lutas);
            for (int j = 0; j < lutas; j++) { short a = r.GetShort(); short b = r.GetShort(); short v = r.GetShort(); lista.Add((a, b, v)); }
            c.Rodadas.Add((nome, lista));
        }
        c.RodadaAtual = r.GetByte();
        c.MinhaChave = r.GetShort();
        c.CorpoA = r.GetInt();
        c.CorpoB = r.GetInt();
        c.Centro = r.GetVec();
        return c;
    }
}
