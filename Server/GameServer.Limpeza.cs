using Godot;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;

namespace Jandirus.Server;

/// <summary>
/// A LIMPEZA TOTAL DO SERVIDOR -- o pedido do dono: *"um verb pra adm no menu P q LIMPA O SERVER
/// TODO -- saves de jogadores, de mapa, construcoes, tudo, dando uma limpa total como se tivesse
/// acabado de rodar pela primeira vez"*.
///
/// ============================ O RISCO NAO E APAGAR DEMAIS. E APAGAR DE MENOS. ============================
/// Uma limpeza que esquece UM arquivo e pior que nenhuma. O mundo volta meio povoado: contas que
/// apontam pra zonas que sumiram, sagas em fase 3 sem chefe, obras de donos que nao existem,
/// dominios cobrando tributo pra fantasmas, tronos ocupados por contas apagadas -- e o cargo nunca
/// mais vaga, porque `CargoDe()` continua devolvendo o dono morto. E o defeito **nao aparece na
/// hora**: aparece dias depois, como "comportamento estranho" que ninguem liga a limpeza.
///
/// Por isso a regra central deste arquivo: **a lista do que apagar e DERIVADA, nao escrita a mao.**
/// Ela se sustenta em tres pernas, e nenhuma delas e uma lista de nomes:
///
///   1. NO DISCO, o alvo e a PASTA (`_store.Pasta`), nao os arquivos dela. Apaga-se tudo o que esta
///      la dentro e que nenhum sistema marcou como <see cref="SistemaDoMundo.Preservar"/> -- hoje so
///      o `admin.log`. Um sistema de persistencia novo nasce dentro da pasta e some junto, sem
///      ninguem lembrar de nada. Cobre ate o `.tmp` orfao de uma escrita atomica interrompida.
///
///   2. NA MEMORIA, cada sistema se INSCREVE com um `Zerar()` (ver <see cref="RegistrarSistemasDoMundo"/>),
///      do mesmo jeito que os `Carregar*` ja se enfileiram em `CarregarVisual()`. Disco limpo com
///      cache sujo e um mundo que mente ate o proximo reinicio -- e que REGRAVA na primeira mudanca.
///
///   3. A TRAVA CONTRA O APODRECIMENTO e a bancada `--wipeteste`: ela lista a pasta e **reprova se
///      sobrou um arquivo que nenhum inscrito reivindica**. E o unico jeito de o arquivo que nascer
///      amanha ser pego por quem o escreveu, e nao por um jogador daqui a tres semanas.
///
/// A prova de que isto era necessario esta no proprio projeto: a lista a mao de
/// `AccountStore.NaoSaoContas` tinha quatro nomes e ja estava tres atras (`conquista.json`,
/// `naves.json`, `missoes-de-cargo.json` nasceram depois e ninguem voltou la). Hoje ela e preenchida
/// por este registro -- ver `CharacterStore.cs`.
/// ======================================================================================================
///
/// ============================ A ORDEM E OBRIGATORIA, E NAO E DETALHE ============================
/// O `wipe-servidor.bat` do projeto BYOND ja avisava disso em letras garrafais -- *"com o dd.exe
/// aberto ele regrava os saves ao fechar"* -- e la a solucao era RECUSAR rodar com o servidor no ar.
/// Aqui o servidor E quem roda a limpeza, entao a recusa nao serve; o que serve e a ordem:
///
///   1. <see cref="_limpezaEmCurso"/> LIGA. E o unico jeito honesto: enquanto ele esta ligado,
///      `Persistir` nao grava linha nenhuma e `Login` recusa quem chega. Sem ele, o `Drop(peer)` --
///      que chama `Persistir` ANTES de soltar -- recria cada conta na saida, e a limpeza se desfaz
///      sozinha no exato gesto de deslogar todo mundo. A bancada mede isto (ver `--wipeteste`).
///   2. Todo mundo cai (jogando E preso na tela de selecao), e as colecoes de sessao esvaziam.
///   3. `Zerar()` de cada inscrito.
///   4. So entao o disco.
///
/// Qualquer outra ordem devolve os arquivos.
/// ============================================================================================
///
/// ============================ O QUE ISTO **NAO** TOCA ============================
/// A fronteira e geografica e o disco confirma: 100% do que o servidor escreve em runtime esta em
/// `user://saves/`, e nada alem disso esta la. Fora dela ficam:
///   * `res://Assets/**` -- CONTEUDO do jogo (racas, skills, mapas, sprites). Apagar isso nao e
///     "primeiro boot", e um servidor onde todo mundo nasce com stat 1 e sem colisao.
///   * a MOBILIA DO MAPA (`Obra.DoMapa`), que nasce do `.objetos` a cada boot e por isso e conteudo
///     e nao mundo -- ver o `Zerar` das construcoes.
///   * `user://config.json` do cliente -- configuracao, e nem esta nesta maquina necessariamente.
///
/// E UMA COISA QUE SOME POR CONSTRUCAO, e por isso e dita em voz alta na previa: banimentos e mutes
/// moram DENTRO do arquivo da conta (`AccountSave.Banida/Calada`), entao apagar contas desbane e
/// descala todo mundo. O `wipe-servidor.bat` do BYOND preservava os dois; aqui preservar exigiria
/// escrever contas-carcaca, e isso e decisao do dono e nao efeito colateral. Entao a previa CONTA
/// quantos vao ser perdoados, e quem confirma sabe.
/// ===============================================================================
/// </summary>
public sealed partial class GameServer
{
	// =====================================================================
	// O REGISTRO
	// =====================================================================
	/// <summary>
	/// UM SISTEMA QUE TEM ESTADO DE MUNDO. E a unidade da inscricao: o que ele escreve no disco,
	/// quanto ele tem agora, e como ele volta ao zero.
	/// </summary>
	private sealed class SistemaDoMundo
	{
		/// <summary>Como ele aparece na previa. Em portugues, porque quem le e o dono do servidor.</summary>
		public string Nome = "";

		/// <summary>
		/// OS ARQUIVOS QUE ELE ESCREVE, so o nome (a pasta e sempre a mesma). Vazio = sistema so de
		/// memoria, que existe aqui pelo `Zerar` -- o relogio do ceu, o povoamento.
		///
		/// Esta lista **nao dirige a exclusao** (quem apaga e a pasta inteira). Ela serve pra duas
		/// coisas: reservar o nome contra uma conta homonima, e dar a bancada o gabarito de quem
		/// reivindica o que.
		/// </summary>
		public string[] Arquivos = [];

		/// <summary>
		/// SOBREVIVE A LIMPEZA: o `admin.log`, a configuracao do servidor e (2026-10-26) o campeao do mundo que acabou -- ver o cabecalho e
		/// `GameServer.CampeaoDoWipe.cs`.
		/// </summary>
		public bool Preservar;

		/// <summary>
		/// CRIVO PROPRIO, pra quem nao tem nome fixo. So as contas usam: o arquivo delas e
		/// `&lt;nome saneado&gt;.json`, entao nenhuma lista consegue nomea-las.
		/// </summary>
		public Func<string, bool>? Reivindica;

		public Func<int> Contar = () => 0;

		/// <summary>O substantivo da contagem: "conta(s)", "construcao(oes) de pe".</summary>
		public string Unidade = "";

		public Action Zerar = () => { };

		/// <summary>Este arquivo (so o nome) e meu? O `.tmp` de uma escrita atomica conta como meu.</summary>
		public bool Meu(string arquivo)
		{
			string n = arquivo.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
				? arquivo[..^4]
				: arquivo;
			return Reivindica != null
				? Reivindica(n)
				: Arquivos.Contains(n, StringComparer.OrdinalIgnoreCase);
		}
	}

	private readonly List<SistemaDoMundo> _sistemasDoMundo = [];

	/// <summary>
	/// A LISTA DE INSCRITOS. Chamada no boot, dentro do `CarregarVisual`, logo depois de o
	/// `AccountStore` existir e ANTES de qualquer varredura da pasta (o `_store.Quantas()` do fim do
	/// boot ja depende dos nomes reservados aqui).
	///
	/// ============================ POR QUE UMA TABELA, E O QUE ISSO AINDA NAO RESOLVE ============================
	/// O ideal seria cada sistema se inscrever do proprio arquivo, e a inscricao nem passar por aqui.
	/// Em C# isso custaria um atributo + varredura por reflexao, ou uma interface + registro estatico
	/// -- e as duas coisas tem o mesmo furo desta tabela: o sistema que nao se inscrever continua
	/// invisivel. Ou seja, **o problema nao se resolve por forma de declaracao**; ele se resolve por
	/// alguem RECLAMAR quando a inscricao falta.
	///
	/// Entao a tabela fica aqui (uma linha por sistema, legivel de uma olhada, com o dado do lado do
	/// nome) e a garantia mora na bancada `--wipeteste`, que varre a pasta de verdade e reprova
	/// arquivo sem dono. Ela e o que faz esta lista NAO apodrecer -- e e por isso que ela existe.
	/// ========================================================================================================
	/// </summary>
	private void RegistrarSistemasDoMundo()
	{
		if (_sistemasDoMundo.Count > 0) return;   // as bancadas sobem o servidor mais de uma vez

		// ---------------------------------------------------------- as contas
		// SEM NOME FIXO: o arquivo e `<conta saneada>.json`. O crivo pergunta o que a bancada precisa
		// perguntar -- "este .json e a conta que ele diz ser?" -- pelo MESMO saneamento que gravou.
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "contas de jogador (com os 3 personagens de cada)",
			Unidade = "conta(s)",
			Reivindica = EhArquivoDeConta,
			Contar = () => _store?.Quantas() ?? 0,
			// O QUE ZERA AQUI E SO O CACHE DE PUNICAO: as contas em si sao arquivos, e quem as
			// carregava (`_contas`/`_logados`) ja esvaziou quando todo mundo caiu. O conjunto dos
			// calados sobreviveria ao wipe e calaria o proximo dono do nome de conta.
			Zerar = () => { _calados.Clear(); },
		});

		// ---------------------------------------------------------- a semente do universo
		// ============================ SEM ESTA INSCRICAO, O WIPE NAO TROCA O MUNDO ============================
		// E o pedido do dono: *"os NPCS estao sempre nascendo IGUAIS a cada WIPE e o UNIVERSO tb"*. A
		// semente virou um arquivo (`universo.json`, ver `GameServer.Semente.cs`), e um arquivo de
		// mundo que nao se inscreve aqui e um arquivo que a bancada `--wipeteste` reprova como orfao --
		// e, pior, que sobreviveria ao wipe deixando o mundo "novo" no universo velho.
		//
		// A CONTAGEM E BINARIA e ela responde "o wipe alcancou a semente?": 1 enquanto a semente da
		// memoria for a que esta gravada nesta pasta, 0 depois do `Zerar` (que ja sorteia o proximo
		// universo). Quem grava o novo e o `AdminLimparServidor`, DEPOIS da vassoura -- ver la.
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "a semente deste universo (planetas, biomas, quem nasce em cada cidade)",
			Arquivos = ["universo.json"],
			Unidade = "universo com endereco",
			Contar = () => _sementeNoDisco ? 1 : 0,
			Zerar = ZerarSemente,
		});

		// ---------------------------------------------------------- construcoes
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "construcoes erguidas por jogador",
			Arquivos = ["mundo.json"],
			Unidade = "construcao(oes) de pe",
			Contar = () => _noChao.Count(o => !o.DoMapa),
			Zerar = ZerarConstrucoes,
		});

		// ---------------------------------------------------------- o cofre da tech de bolso (v0.2.1)
		// O que os itens guardam fora do id: o texto de um livro, as amostras de um recipiente de DNA.
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "o que os itens de tecnologia guardam (textos e amostras)",
			Arquivos = [ArquivoDoCofreDeTech],
			Unidade = "registro(s)",
			Contar = () => _cofreDeTech.Textos.Count + _cofreDeTech.Amostras.Count + _cofreDeTech.Numeros.Count + _cofreDeTech.Plantas.Count
						   + _cofreDeTech.Biblioteca.Count + _cofreDeTech.Companheiros.Count + _cofreDeTech.Maquinas.Count,
			Zerar = () => { _cofreDeTech = new CofreDeTech(); _pescarias.Clear(); _bauAberto.Clear(); },
		});

		// ---------------------------------------------------------- bases
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "bases erguidas por jogador (paredes, pisos e portas)",
			Arquivos = ["bases.json"],
			Unidade = "bloco(s) de pe",
			Contar = () => _bases.Values.Sum(z => z.Celulas.Count),
			Zerar = ZerarBases,
		});

		// ---------------------------------------------------------- naves
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "naves compradas",
			Arquivos = ["naves.json"],
			Unidade = "nave(s)",
			Contar = () => _naves.Count,
			Zerar = () => { _naves.Clear(); _proximaNaveId = 1; },
		});

		// ---------------------------------------------------------- sagas
		// A CONTAGEM E DE ELOS ACORDADOS, e nao de elos: a cadeia inteira existe no `npcs.json` (que
		// e conteudo) desde sempre. O que a limpeza apaga e a FASE de cada um.
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "cadeia de sagas (Freeza, Cell, Boo)",
			Arquivos = ["sagas.json"],
			Unidade = "saga(s) em andamento",
			Contar = () => _sagas.Elos.Count(e => (int)e.Fase != 0),
			Zerar = ZerarSagas,
		});

		// ---------------------------------------------------------- reputacao
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "reputacao com o povo dos planetas",
			Arquivos = ["reputacao.json"],
			Unidade = "registro(s) de fama",
			Contar = () => _reputacao.Values.Sum(l => l.Count),
			Zerar = () => { _reputacao.Clear(); _nomesDaReputacao.Clear(); },
		});

		// ---------------------------------------------------------- conquista
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "dominios de planeta (bandeira, tributo, lealdade)",
			Arquivos = ["conquista.json"],
			Unidade = "planeta(s) dominado(s)",
			Contar = () => _dominios.Count,
			Zerar = () =>
			{
				_dominios.Clear();
				_recadosDeConquista.Clear();
				_ultimaCobrancaDeLealdade = 0;
			},
		});

		// ---------------------------------------------------------- planetas mortos
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "planetas destruidos ou explodindo",
			Arquivos = ["planetas-mortos.json"],
			Unidade = "planeta(s) morto(s)",
			Contar = () => _mortos.Quantos,
			Zerar = () => { _mortos.Limpar(); _proximoTremor.Clear(); _cargaDoPlanetDestroy.Clear(); },
		});

		// ---------------------------------------------------------- nomes dados aos planetas (o batismo)
		// A CONTAGEM E A DOS BATIZADOS, e nao a do livro inteiro: o registro de um mundo que so foi
		// descoberto nao e coisa que o dono reconheca como "dado do servidor". O ZERAR leva os dois -- com
		// o universo sorteado de novo, a seed de um mundo descoberto nao aponta mais pra lugar nenhum.
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "nomes dados a planetas (batismo)",
			Arquivos = ["planetas-nomes.json"],
			Unidade = "planeta(s) batizado(s)",
			Contar = () => _batismos.Batizados.Count(),
			Zerar = () => _batismos.Limpar(),
		});

		// ---------------------------------------------------------- reservas de recurso dos planetas
		// SEM ESTA INSCRICAO O MUNDO NOVO NASCE JA MINERADO: a vassoura leva o `reservas.json`, a memoria fica,
		// e a primeira pessoa que tirar um recurso regrava no mundo "novo" os buracos do velho -- chaveados por
		// seed de um universo que nem existe mais. A CONTAGEM E A DAS MEXIDAS: reserva cheia e a resposta
		// padrao, nao esta no arquivo e nao e coisa que alguem reconheca como "dado do servidor". O SALDO de
		// cada jogador nao mora aqui: ele e da ficha, e some com a conta. Ver `GameServer.Recursos.cs`.
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "reservas de recurso dos planetas (o que ja foi minerado de cada um)",
			Arquivos = ["reservas.json"],
			Unidade = "planeta(s) com a reserva mexida",
			Contar = ReservasMexidas,
			Zerar = ZerarReservas,
		});

		// ---------------------------------------------------------- esferas do dragao
		// ============================ A CONTAGEM E DE SET DE JOGADOR, E O ETERNO FICA DE FORA ============================
		// Mesma disciplina (e mesmo motivo) da contagem das sagas: o Porunga de Namek e CONTEUDO -- ele
		// nasce do manifesto de mapas mais as constantes de `Core/Magic/Esferas.cs`, existe num servidor
		// que ninguem jogou, e a limpeza o RECRIA em vez de apaga-lo (ver `RemontarOMundoNovo`). Conta-lo
		// aqui faria a previa prometer apagar uma coisa que nao vai sumir, e a bancada -- que cobra zero
		// depois do wipe -- ficaria vermelha em cima de um servidor perfeito.
		//
		// O QUE ESTA LINHA CONTA E EXATAMENTE O QUE O DONO PEDIU: *"principalmente as esferas criadas por
		// jogadores"*. Cada set e uma estatua com as sete penduradas nela e um dono escrito dentro; some
		// o set, somem as tres coisas juntas. O inventario do `ZerarEsferas` diz o que vai junto e o que
		// mora noutro sistema.
		// ============================================================================================================
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "estatuas do dragao erguidas por jogador (com as sete esferas de cada)",
			Arquivos = ["esferas.json"],
			Unidade = "set(s) de esferas de jogador",
			Contar = () => _sets.Count(s => !s.Eterno && !EhCopia(s)),   // (2026-12-06, o pedido 302) a copia de um jogador nao e outra estatua
			Zerar = ZerarEsferas,
		});

		// Black Star: arquivo proprio. A contagem fica em zero -- elas nascem de novo no wipe, como o Porunga,
		// e conta-las faria a previa prometer apagar o que a limpeza recria.
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "Esferas de Estrela Negra (um set global, espalhado por planetas)",
			Arquivos = ["esferas-negras.txt"],
			Unidade = "vinculo(s) que o wipe apaga",
			Contar = () => 0,
			Zerar = ZerarNegras,
		});

		// ---------------------------------------------------------- super esferas
		// ============================ SEM ESTA INSCRICAO, O SUPER SHENRON FICA TRANCADO PRA SEMPRE ============================
		// E o achado mais duro da medicao, e ele nao e "um fantasma a mais": a PROCURACAO da lingua dos
		// deuses (`_benefSig`) persiste no `superesferas.json`, e as tres portas que a desfazem exigem uma
		// pessoa que a limpeza acabou de apagar -- `ChamarOSuperShenron` quer o pedinte ONLINE,
		// `TransferirAGuarda` recusa quem carrega procuracao alheia, e `RevogarAGuarda` so aceita o
		// proprio beneficiario. Um mundo "novo" herdando essa linha nasce com o Super Shenron inalcancavel
		// e as sete impossiveis de trocar de mao, e a unica saida seria um SEGUNDO comando de admin
		// (`sdb_reset`) pra desfazer o que a limpeza deveria ter desfeito.
		//
		// E HAVIA CONTAMINACAO CRUZADA, medida: no primeiro tique depois do wipe, `TickDasSuperEsferas`
		// derrubava as disputas herdadas e chamava `RecadoAoDono` antes de morrer -- que enfileira em
		// `_recadosDeConquista` e chama `SalvarConquista()`. Ou seja, um sistema NAO inscrito ressuscitava
		// o `conquista.json` de um sistema inscrito, com um recado pra uma assinatura que nao existe mais.
		// Com `_disputasDeSuper` vazio, nao ha o que derrubar e nao ha recado.
		// ================================================================================================================
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "Super Esferas: posse, disputa e a procuracao do Super Shenlong",
			Arquivos = ["superesferas.json"],
			Unidade = "vinculo(s) com as Super Esferas",
			Contar = QuantoAsSupersPrendem,
			Zerar = ZerarSuperEsferas,
		});

		// ---------------------------------------------------------- deveres de cargo
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "deveres de cargo em curso (+ o cofre da Terra)",
			Arquivos = ["missoes-de-cargo.json"],
			Unidade = "ficha(s) de dever",
			Contar = () => _missoes.Count,
			Zerar = () => { _missoes.Clear(); _cofreDaTerra = 0; _proximaVoltaDasMissoes = 0; },
		});

		// ---------------------------------------------------------- a Patrulha Galactica e o Jornal Galactico (2026-10-31, o pedido 198)
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "a Patrulha Galactica (procurados, penas, recompensas) e o Jornal Galactico",
			Arquivos = ["patrulha.json", "jornal.json"],
			Unidade = "ficha(s) da Patrulha",
			Contar = () => _patrulha.Count,
			Zerar = ZerarAPatrulha,
		});

		// (2026-12-16, o pedido 412) So os visuais escolhidos sobrevivem. A economia, as historias e a progressao pertencem ao mundo.
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "universo vivo", Arquivos = [Arquivo412], Unidade = "personagem(ns)",
			Contar = () => _m412.Pessoas.Count, Zerar = LimparMundo412,
		});
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "lembrancas visuais (SOBREVIVE a limpeza)", Arquivos = [ArquivoLegado412], Preservar = true,
			Unidade = "lembranca(s)", Contar = () => _legado412.Count,
		});

		// ---------------------------------------------------------- os viloes de saga soltos (2026-10-31, o pedido 198g)
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "os viloes de saga soltos (o chefe que venceu e explodiu Namek ou a Terra)",
			Arquivos = ["viloes-soltos.json"],
			Unidade = "vilao(oes) solto(s)",
			Contar = () => _soltos.Count,
			Zerar = ZerarOsSoltos,
		});

		// ---------------------------------------------------------- cargos
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "tronos ocupados (Guardiao, Kaio, Rei de Vegeta...)",
			Arquivos = ["cargos.txt"],
			Unidade = "cargo(s) com dono",
			Contar = () => _tronos.Count,
			Zerar = () => { _tronos.Clear(); _personagensDosTronos.Clear(); },   // (2026-10-26) e os personagens deles
		});

		// ---------------------------------------------------------- discipulado
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "vinculos de mestre e aluno",
			// (o segundo arquivo e o DIARIO de cada vinculo -- o que a aba Alunos/Mestre mostra; nasce e morre com ele: ver `GameServer.Alunos.cs`)
			Arquivos = ["mestres.txt", NomeDoArquivoDosDiarios],
			Unidade = "discipulado(s)",
			Contar = () => _mestreDe.Count,
			Zerar = () => { _mestreDe.Clear(); _nomePorAssinatura.Clear(); ZerarDiarios(); },
		});

		// ---------------------------------------------------------- aprendizes de Kaioshin (2026-10-19)
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "aprendizes de Kaioshin",
			Arquivos = [ArquivoDosAprendizes],
			Unidade = "vinculo(s)",
			Contar = () => _aprendizes.Count,
			Zerar = () => { _aprendizes.Clear(); _ofertasDeAprendiz.Clear(); },
		});

		// ---------------------------------------------------------- herdeiros
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "linha de sucessao do trono de Vegeta",
			Arquivos = ["herdeiros.txt"],
			Unidade = "herdeiro(s)",
			Contar = () => _herdeirosDeVegeta.Count,
			Zerar = () => { _herdeirosDeVegeta.Clear(); _convitesDeAnciao.Clear(); },
		});

		// ---------------------------------------------------------- titulo do Deus da Destruicao
		// A CONTAGEM E BINARIA porque o estado e um so: ou ha um relogio de titulo correndo, ou nao ha.
		//
		// O `Zerar` E O QUE SO MEXE NA MEMORIA, e nao o `LimparEstadoDoTitulo` do titulo que vaga em jogo, que
		// tambem grava. No passo 3 daqui a gravacao era so inutil -- a vassoura do passo 4 apaga. Na bancada
		// ela caia em dois lugares errados: na caixa, antes de o `CarregarSemente` olhar a pasta (o "primeiro
		// boot" era lido como save antigo), e na pasta de verdade, no `finally` do `NaCaixa`. E o motivo do
		// `ZerarSemente` e do `ZerarTorneio`; quem mede e a secao 12 da `--wipeteste`.
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "relogio do titulo de Deus da Destruicao",
			Arquivos = ["titulo.txt"],
			Unidade = "titulo em disputa",
			Contar = () => _duelo.TituloDesde != 0 || _tarefaAlvo.Length > 0 || _tarefaFalhas > 0 ? 1 : 0,
			Zerar = ZerarEstadoDoTitulo,
		});

		// ---------------------------------------------------------- torneios
		// ============================ SEM ESTA INSCRICAO, O MUNDO NOVO SEGUE O CALENDARIO DO VELHO ============================
		// A agenda dos torneios (`torneio.json`, ver `GameServer.Torneio.cs`) nasceu depois deste registro
		// e ficou fora dele. A bancada `--wipeteste` reprovava o arquivo como orfao, e em jogo era o modo de
		// falha do cabecalho, sem tirar nem por: a vassoura apagava o arquivo, a memoria da agenda ficava,
		// e a primeira mudanca regravava no mundo "novo" as datas contadas a partir de um torneio que ele
		// nunca teve. O inventario do que sobrevivia esta no `ZerarTorneio`.
		//
		// A CONTAGEM E BINARIA, como a do titulo: o estado e um calendario so. Zero e a agenda de um
		// primeiro boot (so o primeiro Torneio da Terra marcado); um e qualquer coisa alem disso -- um
		// torneio ja aberto alguma vez, o do Outro Mundo a caminho, ou uma chave em disputa agora.
		// ====================================================================================================================
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "torneios de artes marciais (a agenda da Terra e do Outro Mundo, e o que estiver em disputa)",
			Arquivos = ["torneio.json"],
			Unidade = "calendario de torneios em curso",
			Contar = () => CalendarioDeTorneiosAndou ? 1 : 0,
			Zerar = ZerarTorneio,
		});

		// ---------------------------------------------------------- os bebes a caminho (2026-10-17)
		// Um bebe e de um casal DESTE mundo: no mundo novo os pais nem existem, e a oferta da criacao apontaria pra eles. Ver
		// `GameServer.Filhos.cs`.
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "os bebes a caminho (os filhos que ainda nao nasceram)",
			Arquivos = [NomeDoArquivoDosBebes],
			Unidade = "bebe a caminho",
			Contar = () => _bebes.Bebes.Count,
			Zerar = ZerarBebes,
		});

		// ---------------------------------------------------------- o calendario (2026-10-17)
		// A origem e o 1 de Luty do ano 1 DESTE mundo: o mundo novo comeca hoje -- o `fdel("Year")` da limpeza do DM (`SettingsDatum.dm:225`).
		// A CONTAGEM E BINARIA: zero e o primeiro dia de um mundo novo. Ver `GameServer.Calendario.cs`.
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "o calendario (o dia, o mes e o ano deste mundo)",
			Arquivos = [NomeDoArquivoDoCalendario],
			Unidade = "calendario em curso",
			Contar = () => CalendarioAndou ? 1 : 0,
			Zerar = ZerarCalendario,
		});

		// ---------------------------------------------------------- a visita do Bills
		// O arquivo guarda so a FASE da historia (dormindo, a caminho, na Terra, em casa): os corpos e a casa sao
		// deduzidos -- a casa sai da semente do universo, que a limpeza troca, entao ela muda de lugar sozinha. Sem
		// esta inscricao o mundo novo nasceria com o Bills ja "em casa" e as coordenadas do mundo velho na memoria.
		// A CONTAGEM E BINARIA: zero e a historia adormecida de um primeiro boot.
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "a visita do Bills (em que pe a historia dele esta)",
			Arquivos = [NomeDoArquivoDaVisita],
			Unidade = "historia do Bills em andamento",
			Contar = () => _visita.Fase != Jandirus.Core.Npc.FaseDaVisita.Dormindo ? 1 : 0,
			Zerar = ZerarBills,
		});

		// ---------------------------------------------------------- o relogio do mundo
		// SEM ARQUIVO, e ele precisa estar aqui mesmo assim: uma limpeza que se propoe a devolver o
		// "primeiro boot" nao pode deixar o mundo novo nascer num dia in-game arbitrario -- os prazos
		// de cargo sairiam tortos a partir do primeiro tique.
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "adianto do relogio do ceu (manivela de admin/bancada)",
			Unidade = "relogio adiantado",
			Contar = () => _adiantoDoCeu != 0 ? 1 : 0,
			Zerar = () => _adiantoDoCeu = 0,
		});

		// ---------------------------------------------------------- povoamento e invasoes
		// TAMBEM SEM ARQUIVO. Os habitantes sao corpos em `_players` e somem quando ele esvazia; o
		// que sobreviveria e o CONTADOR de lugares (que sorteia a ficha de cada NPC) e as campanhas
		// em voo -- um mundo "novo" cujo primeiro cidadao nasce com a semente do mundo anterior.
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "povoamento e invasoes em voo",
			Unidade = "invasao(oes)",
			Contar = () => _invasoes.Count,
			Zerar = () =>
			{
				_filaDoPovoamento.Clear();
				_lugaresDoPovoamento.Clear();
				_proximaManutencao = 0;
				_relogioDoPovoamento = 0;
				_invasoes.Clear();
				_arranques.Clear();
				_proximaCampanha.Clear();
			},
		});

		// ---------------------------------------------------------- o que SOBREVIVE
		// O `admin.log` e a unica testemunha do que os administradores fizeram -- inclusive de quem
		// rodou esta limpeza. O `wipe-servidor.bat` do BYOND tambem preservava os logs, e pelo mesmo
		// motivo: um poder sem rastro e um poder em que ninguem confia, inclusive quem o tem.
		//
		// Ele esta INSCRITO (e nao numa excecao a parte) porque e assim que a bancada sabe que ele
		// tem dono: um `admin.log` fora do registro seria reprovado como arquivo orfao.
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "trilha de acoes de admin (SOBREVIVE a limpeza)",
			Arquivos = ["admin.log"],
			Preservar = true,
			Unidade = "arquivo de log",
			Contar = () => 0,
		});

		// (2026-10-26) O CAMPEAO DO MUNDO QUE ACABOU -- o pedido 94 do dono: o personagem mais forte vira o chefe secreto do mundo novo.
		// Ele SOBREVIVE de proposito (e a unica coisa do mundo velho que atravessa pro novo), e quem o reescreve e a propria limpeza, no
		// passo 1b do `ExecutarLimpeza`, com o campeao do mundo que esta acabando. Ver `GameServer.CampeaoDoWipe.cs`.
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "o campeao do mundo anterior -- o chefe secreto do mundo novo (SOBREVIVE a limpeza)",
			Arquivos = [ArquivoDoCampeao],
			Preservar = true,
			Unidade = "campeao guardado",
			Contar = () => 0,
		});

		// (v0.3.0) A CONFIGURACAO DO SERVIDOR -- hoje, o modo das racas dos personagens novos (`GameServer.ModoDeRacas.cs`).
		// Tambem SOBREVIVE: ela e do SERVIDOR (quem hospeda escolheu, ou um admin), e a limpeza devolve o primeiro boot do MUNDO.
		_sistemasDoMundo.Add(new SistemaDoMundo
		{
			Nome = "configuracao do servidor -- o modo das racas (SOBREVIVE a limpeza)",
			Arquivos = [NomeDoArquivoDoServidor],
			Preservar = true,
			Unidade = "arquivo de configuracao",
			Contar = () => 0,
		});

		// A INSCRICAO RESERVA O NOME. E o que impede a conta chamada "naves" de gravar por cima da
		// frota do servidor -- ver o cabecalho de `AccountStore.NaoSaoContas`, e o defeito que isto
		// conserta. Feito daqui, e nao la, porque so aqui alguem sabe a lista inteira.
		foreach (SistemaDoMundo s in _sistemasDoMundo)
			foreach (string a in s.Arquivos)
				AccountStore.ReservarArquivo(a);

		GD.Print($"[limpeza] {_sistemasDoMundo.Count} sistema(s) de mundo inscritos | "
			   + $"{AccountStore.ArquivosReservados.Count} nome(s) de arquivo reservados");
	}

	/// <summary>
	/// ESTE `.json` DA PASTA E UMA CONTA DE VERDADE?
	///
	/// Nao basta "termina em .json e nao esta na lista dos outros" -- era exatamente essa a
	/// heuristica que deixava um arquivo novo passar por conta. Aqui a pergunta e a forte: o
	/// conteudo desserializa como <see cref="AccountSave"/>, tem nome de conta, e o nome SANEADO
	/// dele produz este mesmo arquivo. Um `clima.json` que alguem criar amanha reprova nas tres.
	/// </summary>
	private bool EhArquivoDeConta(string arquivo)
	{
		if (_store == null || !arquivo.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return false;
		try
		{
			string texto = System.IO.File.ReadAllText(System.IO.Path.Combine(_store.Pasta, arquivo));
			AccountSave? a = System.Text.Json.JsonSerializer.Deserialize<AccountSave>(
				texto, new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
			if (a == null || a.Conta.Length == 0) return false;
			return string.Equals(AccountStore.NomeDeArquivo(a.Conta) + ".json", arquivo,
								 StringComparison.OrdinalIgnoreCase);
		}
		catch { return false; }
	}

	// =====================================================================
	// OS `Zerar` QUE NAO CABEM NUMA LINHA
	// =====================================================================
	/// <summary>
	/// AS CONSTRUCOES SOMEM, A MOBILIA DO MAPA FICA -- e a distincao e a fronteira do pedido.
	///
	/// `_noChao` guarda as duas coisas: o que um jogador ergueu e as maquinas que o `.objetos` do
	/// mapa ja trazia (banco, bancada, sala de gravidade). As segundas nascem do disco de CONTEUDO a
	/// cada boot e nao vao pro `mundo.json` (ver `GravarMundoEm`) -- limpa-las aqui deixaria o
	/// servidor "novo" sem banco e sem bancada, que e o oposto de "como se tivesse acabado de rodar
	/// pela primeira vez".
	///
	/// E A COLISAO PRECISA SER REFEITA, senao o mundo limpo fica com PAREDE INVISIVEL onde havia
	/// construcao: `AplicarColisaoDasObras` escreveu celulas bloqueadas no mapa da zona no boot, e
	/// esvaziar a lista nao desfaz o que ja foi escrito. Refazer por zona e barato (ele reconstroi a
	/// camada inteira a partir do que sobrou) e e o mesmo metodo que o boot usa.
	/// </summary>
	private void ZerarConstrucoes()
	{
		// AS ZONAS AFETADAS SAO COLHIDAS ANTES: depois do `RemoveAll` nao ha mais de onde tirar.
		// As naves entram na mesma conta porque nave parada tambem bloqueia celula, e o
		// `AplicarColisaoDasObras` refaz as duas camadas na mesma passada.
		foreach (Obra o in _noChao) if (!o.DoMapa) _zonasPorRecolidir.Add(o.Zona);
		foreach (Nave n in _naves) _zonasPorRecolidir.Add(n.Zona);

		_noChao.RemoveAll(o => !o.DoMapa);
		_obrasSemLugar.Clear();   // a limpeza total leva tambem o que o carregamento tinha deixado fora do mundo (`CarregarMundoDeDisco`)
		_proximaObraId = _noChao.Count > 0 ? _noChao.Max(o => o.Id) + 1 : 1;

		// JA SE REFAZ O QUE DA AQUI, pra quem chamar este `Zerar` sozinho (a bancada) ver o efeito
		// completo -- mas as celulas das NAVES so caem na passada final, porque `_naves` ainda esta
		// cheio neste ponto. Ver `RefazerColisaoDeTudo`.
		foreach (ZoneKey z in _zonasPorRecolidir) AplicarColisaoDasObras(z);
	}

	/// <summary>
	/// AS ZONAS QUE TINHAM OBRA OU NAVE -- guardadas entre o `Zerar` e a passada final.
	///
	/// ============================ SEM ISTO, PLANETA GERADO FICA COM PAREDE INVISIVEL ============================
	/// A passada final varria `_catalogo.Todas`, que so conhece as zonas PRE-FEITAS -- as de arquivo.
	/// Uma nave parada num planeta SORTEADO nao esta em nenhuma delas, e a celula dela continuaria
	/// bloqueada no mundo "limpo": uma parede invisivel no meio do nada, num planeta onde nunca houve
	/// nave nenhuma, sem nada no disco que explicasse.
	///
	/// A ordem dos inscritos e o que cria a janela: `ZerarConstrucoes` roda com `_naves` ainda cheio,
	/// entao ele reblocqueia as celulas das naves que estao prestes a sumir. Inverter a ordem da lista
	/// resolveria hoje e quebraria no dia em que alguem a reordenasse -- guardar as zonas resolve
	/// independente de ordem, que e a unica forma que continua valendo depois.
	/// ========================================================================================================
	/// </summary>
	private readonly HashSet<ZoneKey> _zonasPorRecolidir = [];

	/// <summary>
	/// A CADEIA VOLTA ADORMECIDA -- e nao "vazia".
	///
	/// `EstadoDasSagas` novo teria a lista de elos VAZIA, e o `TickDasSagas` procura o estado de cada
	/// elo do `npcs.json` la dentro. O boot resolve isso alinhando estado a cadeia (`CarregarSagas`);
	/// aqui a mesma linha e refeita, senao a primeira saga do mundo novo nunca comeca.
	/// </summary>
	private void ZerarSagas()
	{
		CancelarRevanche429();
		if (Array.Find(_cadeia, e => e.Id == Namek429) is { } namek) TirarANaveDoElo(namek);
		_sagas = new Jandirus.Core.Npc.EstadoDasSagas();
		SincronizarArenaCell429();
		foreach (Jandirus.Core.Npc.EloDaSaga e in _cadeia)
			_sagas.Elos.Add(new Jandirus.Core.Npc.EstadoDoElo { Id = e.Id });
		_sagasPorRetomar = true;
		AtualizarOCorteDaSaga();   // (2026-12-06, o pedido 300) a cadeia do comeco: o corte dos ganhos volta -- ver `GameServer.Ganhos.cs`
	}

	/// <summary>
	/// **O QUE O MUNDO NOVO PRECISA TER** -- a passada que roda DEPOIS de todos os `Zerar`.
	///
	/// ============================ POR QUE ISTO NAO CABE DENTRO DE UM `Zerar` ============================
	/// Os `Zerar` respondem "o que este sistema precisa ESQUECER", e cada um responde sozinho. Estas duas
	/// linhas respondem a outra pergunta -- "o que o mundo limpo precisa TER" --, e nenhuma das duas tem
	/// resposta antes de todos os outros terem falado:
	///
	///   * A COLISAO so pode ser refeita depois de `_naves` esvaziar, senao ela reblocqueia as celulas de
	///     naves que estao prestes a sumir (o motivo inteiro esta no `_zonasPorRecolidir`).
	///   * O SET ETERNO DE NAMEK so pode ser erguido depois de o RELOGIO voltar ao lugar. `AtivoEm` e um
	///     carimbo absoluto do <see cref="TempoDoMundo"/>, e o `_adiantoDoCeu` (a manivela de
	///     admin/bancada) e zerado por OUTRO inscrito. Erguido antes dele, o Porunga do mundo novo
	///     nasceria apagado por todo o tamanho do adianto -- e nada no jogo diria por que.
	///
	/// Resolver isso pela ORDEM da tabela funcionaria hoje e quebraria no dia em que alguem a
	/// reordenasse. Uma passada depois de todos vale independente de ordem, que e a unica forma que
	/// continua valendo depois.
	/// ================================================================================================
	///
	/// ============================ E O ETERNO VOLTA **SEM REINICIAR**, que era o buraco ============================
	/// `ErguerOSetEterno` so tinha um chamador: o boot (`CarregarEsferas`). Um `Zerar` que so esvaziasse
	/// as listas deixaria Namek SEM Esferas do Dragao ate o proximo reinicio do servidor -- e a limpeza
	/// roda com o servidor no ar. E palavra por palavra o modo de falha que o `ZerarSagas` documenta
	/// ("senao a primeira saga do mundo novo nunca comeca").
	///
	/// Chamar de novo e barato e idempotente: com um eterno de pe ele sai na primeira linha pro zelador.
	/// ========================================================================================================
	/// </summary>
	private void RemontarOMundoNovo()
	{
		RefazerColisaoDeTudo();
		ErguerOSetEterno();
	}

	/// <summary>
	/// A PASSADA FINAL DA COLISAO: toda zona pre-feita, MAIS as que tinham obra ou nave.
	///
	/// As duas metades sao necessarias e nenhuma cobre a outra: o catalogo pega as zonas de arquivo
	/// (inclusive as que tinham obra e cujo registro ja sumiu da lista), e o
	/// <see cref="_zonasPorRecolidir"/> pega os planetas SORTEADOS, que nao estao em catalogo nenhum.
	/// </summary>
	private void RefazerColisaoDeTudo()
	{
		if (_catalogo != null)
			foreach (ZoneEntry e in _catalogo.Todas) AplicarColisaoDasObras(ZoneKey.Premade(e.Zona));

		foreach (ZoneKey z in _zonasPorRecolidir) AplicarColisaoDasObras(z);
		_zonasPorRecolidir.Clear();
	}

	// =====================================================================
	// A PREVIA -- o PRIMEIRO dos dois passos
	// =====================================================================
	/// <summary>
	/// LIGADO, O SERVIDOR NAO GRAVA NADA E NAO ACEITA NINGUEM.
	///
	/// Ver a ordem no cabecalho: sem este bit, deslogar todo mundo RECRIA cada conta (o `Drop` chama
	/// `Persistir` antes de soltar) e a limpeza se desfaz no proprio gesto de fazer a limpeza.
	/// </summary>
	private bool _limpezaEmCurso;

	public bool LimpezaEmCurso => _limpezaEmCurso;

	/// <summary>A conta que pediu a previa, o codigo sorteado, e ate quando ele vale (Unix ms).</summary>
	private string _limpezaPedidaPor = "", _limpezaCodigo = "";
	private long _limpezaVenceEm;

	/// <summary>
	/// QUANTO TEMPO O CODIGO VALE. Um minuto: tempo de ler oito linhas e digitar quatro caracteres,
	/// e curto o bastante pra que um painel esquecido aberto nao seja uma arma carregada em cima da
	/// mesa. Vencido, o verb manda pedir de novo -- e a previa e recontada, o que tambem e certo:
	/// confirmar com uma contagem de dez minutos atras e confirmar outra coisa.
	/// </summary>
	private const long ValidadeDaPrevia = 60_000;

	/// <summary>
	/// O ALFABETO DO CODIGO: sem `O`, `0`, `I`, `1`. Um codigo que se le errado vira um codigo que
	/// se digita errado, e o custo disso aqui e o admin achar que o servidor recusou por outro
	/// motivo. Quatro caracteres deste conjunto dao ~1 milhao de combinacoes -- nao e criptografia,
	/// e uma tranca contra o dedo escorregando.
	/// </summary>
	private const string AlfabetoDoCodigo = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

	/// <summary>
	/// O INVENTARIO DO QUE VAI SUMIR, uma linha por sistema com CONTAGEM.
	///
	/// So o que tem alguma coisa. As linhas zeradas viram um resumo no fim -- oito linhas com "0" no
	/// meio da lista e ruido, e ruido e o que faz ninguem ler o aviso importante.
	/// </summary>
	private List<string> InventarioDaLimpeza()
	{
		var linhas = new List<string>();
		int vazios = 0;

		foreach (SistemaDoMundo s in _sistemasDoMundo)
		{
			if (s.Preservar) continue;
			int n;
			try { n = s.Contar(); }
			catch (Exception e)
			{
				// UM CONTADOR QUEBRADO NAO PODE ESCONDER A PREVIA INTEIRA. Ele aparece na lista com o
				// erro escrito: "nao sei quantos" e uma resposta honesta e visivel; sumir nao e.
				linhas.Add($"?  {s.Nome} -- nao consegui contar ({e.Message})");
				continue;
			}
			if (n == 0) { vazios++; continue; }
			linhas.Add($"{n:N0}  {s.Unidade} -- {s.Nome}");
		}

		// AS DUAS LINHAS QUE NAO SAO CONTAGEM DE SISTEMA, e as duas importam pra decisao.
		int online = Jogadores.Count();
		if (online > 0) linhas.Add($"{online}  jogador(es) ONLINE -- todos caem, sem salvar");

		int banidas = 0, caladas = 0;
		foreach (AccountSave a in _store?.Todas() ?? [])
		{
			if (a.Banida) banidas++;
			if (a.Calada) caladas++;
		}
		if (banidas + caladas > 0)
			linhas.Add($"{banidas}  banimento(s) e {caladas} mute(s) -- PERDOADOS (moram dentro da conta)");

		if (vazios > 0) linhas.Add($"({vazios} outro(s) sistema(s) ja estao vazios)");
		// (2026-10-26) E QUEM VIRA O CAMPEAO -- o pedido 94: quem confirma sabe quem o mundo novo vai encontrar. Ver `GameServer.CampeaoDoWipe.cs`.
		// (2026-12-11, o pedido 369) ...menos com o proximo mundo SEM campeao, escolhido pelo admin: a linha diz isso no lugar
		if (_proximoMundo.SemCampeao) linhas.Add(FraseDoProximoMundo("campeao", "0"));
		else if (OMaisForteDoMundo() is { } campeao)
			linhas.Add($"o campeão deste mundo, {campeao.Save.Nome} (BP base {campeao.Save.Ficha.BP:N0}), vira o chefe secreto do próximo -- SOBREVIVE");
		// (2026-12-11, o pedido 369) E O RESTO DO PROXIMO MUNDO que o admin escolheu. O "como hoje" nao vira linha: sem escolha, a previa e a
		// de sempre.
		if (_proximoMundo.BpInicial is { } bp) linhas.Add(FraseDoProximoMundo("bp", bp ? "1" : "0"));
		if (_proximoMundo.Racas is { } racas) linhas.Add(FraseDoProximoMundo("aleatorias", racas == Jandirus.Core.Races.ModoDeRacas.Aleatorio ? "1" : "0"));
		if (_proximoMundo.SemPlanetaVegeta) linhas.Add(FraseDoProximoMundo("vegeta", "0"));
		linhas.Add("o admin.log SOBREVIVE -- e a unica testemunha de quem limpou");
		return linhas;
	}

	/// <summary>
	/// PASSO 1: monta a previa, sorteia o codigo e manda pro painel.
	///
	/// O codigo e sorteado AQUI e nunca sai do servidor a nao ser neste pacote. Ele e o que separa
	/// "cliquei sem querer" de "eu quis": pra apagar o servidor o admin precisa ter visto a lista,
	/// ter lido quatro caracteres que so existem nesta tela e digita-los dentro de um minuto.
	/// </summary>
	private void AdminPrepararLimpeza(ServerPlayer adm)
	{
		if (_store == null) { Avisar(adm, "este servidor nao guarda nada em disco -- nao ha o que limpar."); return; }

		var sb = new System.Text.StringBuilder(4);
		Span<byte> b = stackalloc byte[4];
		// `System.Security.Cryptography` escrito por extenso: `Godot.RandomNumberGenerator` (o node
		// de sorteio) esta no escopo e o nome cru fica ambiguo -- a mesma armadilha que o
		// `System.Environment` do `Registrar` ja pagou neste projeto.
		System.Security.Cryptography.RandomNumberGenerator.Fill(b);
		foreach (byte x in b) sb.Append(AlfabetoDoCodigo[x % AlfabetoDoCodigo.Length]);

		_limpezaCodigo = sb.ToString();
		_limpezaPedidaPor = adm.Conta;
		_limpezaVenceEm = NowMs() + ValidadeDaPrevia;
		_proximoMundoDaPrevia = _proximoMundo;   // (2026-12-11, o pedido 369) o proximo mundo que esta previa mostra: a confirmacao so vale com ele

		List<string> linhas = InventarioDaLimpeza();
		MandarPrevia(adm, _limpezaCodigo, linhas);

		GD.Print($"[limpeza] {adm.Name} ({adm.Conta}) pediu a previa da limpeza total -- "
			   + string.Join(" | ", linhas));
	}

	private void MandarPrevia(ServerPlayer adm, string codigo, List<string> linhas)
	{
		var w = Protocol.Begin(Protocol.S2C.Limpeza);
		w.Put(codigo);
		w.Put((ushort)(ValidadeDaPrevia / 1000));
		w.Put((byte)Math.Min(linhas.Count, byte.MaxValue));
		foreach (string l in linhas.Take(byte.MaxValue)) w.Put(l);
		adm.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Fecha o painel de perigo do admin: previa consumida, ou vencida.</summary>
	private void CancelarPrevia(ServerPlayer adm)
	{
		_limpezaCodigo = _limpezaPedidaPor = "";
		_limpezaVenceEm = 0;
		MandarPrevia(adm, "", []);
	}

	// =====================================================================
	// PASSO 2: A LIMPEZA
	// =====================================================================
	/// <summary>
	/// APAGA O SERVIDOR INTEIRO. So roda com o codigo da previa, digitado, dentro do prazo, pela
	/// MESMA conta que pediu.
	///
	/// A ordem esta no cabecalho deste arquivo e ela e a parte que importa.
	/// </summary>
	private void AdminLimparServidor(ServerPlayer adm, string codigo)
	{
		if (_store == null) { Avisar(adm, "este servidor nao guarda nada em disco."); return; }

		codigo = codigo.Trim().ToUpperInvariant();
		if (_limpezaCodigo.Length == 0)
		{
			Avisar(adm, "peca a previa antes -- e ela que mostra o que vai sumir e sorteia o codigo.");
			return;
		}
		if (NowMs() > _limpezaVenceEm)
		{
			Avisar(adm, "o codigo venceu. Peca a previa de novo (a contagem tambem sera refeita).");
			CancelarPrevia(adm);
			return;
		}
		if (!string.Equals(_limpezaPedidaPor, adm.Conta, StringComparison.OrdinalIgnoreCase))
		{
			// QUEM PEDIU E QUEM CONFIRMA. Sem isto, um admin veria a lista e outro apertaria o
			// gatilho com um codigo que ele nao leu -- e a contagem que apareceu na tela de um
			// nao seria o que o outro apagou.
			Avisar(adm, "quem pediu esta previa foi outra conta. Peca a sua.");
			return;
		}
		if (!string.Equals(_limpezaCodigo, codigo, StringComparison.Ordinal))
		{
			Avisar(adm, $"codigo errado. Digite exatamente o que esta na tela ({_limpezaCodigo.Length} caracteres).");
			return;
		}
		// (2026-12-11, o pedido 369) AS ESCOLHAS DO PROXIMO MUNDO SAO AS QUE A PREVIA MOSTROU. Mudadas depois dela (pelo `/nextworld`, ou por
		// outro admin), quem confirma estaria confirmando um mundo que nao leu -- e a previa e refeita, como a do codigo vencido.
		if (_proximoMundoDaPrevia != _proximoMundo)
		{
			Avisar(adm, "as escolhas do próximo mundo mudaram depois da prévia. Peça a prévia de novo.");
			CancelarPrevia(adm);
			return;
		}

		// ---------------------------------------------------------- o rastro, ANTES de apagar
		// Escrito agora e nao depois, e com a contagem: depois da limpeza nao ha mais como contar
		// nada, e uma linha de log que diz so "limpou" nao responde a pergunta que alguem vai fazer.
		List<string> inventario = InventarioDaLimpeza();
		Registrar(adm, "LIMPEZA TOTAL DO SERVIDOR -- " + string.Join(" | ", inventario));

		GD.Print("[limpeza] ================ LIMPEZA TOTAL ================");
		foreach (string l in inventario) GD.Print("[limpeza]   " + l);

		_limpezaCodigo = _limpezaPedidaPor = "";
		_limpezaVenceEm = 0;

		ResultadoDaLimpeza r = ExecutarLimpeza(adm);

		// ---------------------------------------------------------- o mundo novo como o admin o escolheu (2026-12-11, o pedido 369)
		// AQUI, E NAO NO `ExecutarLimpeza`, por duas razoes: a da semente logo abaixo (os livros das sagas e dos mortos que ele grava sairiam
		// na vassoura do passo 4), e as escolhas sao do VERB -- as que a previa confirmada mostrou. As secoes da `--wipeteste` que chamam a
		// limpeza direto, a `--campeaoteste` e as outras medem o primeiro boot de sempre; quem atravessa o verb inteiro com as escolhas e a
		// secao 14 (`SecaoDoProximoMundo`). Ver o fim deste arquivo.
		AplicarOProximoMundo(_proximoMundo);

		// ---------------------------------------------------------- o endereco do mundo novo
		// ============================ AQUI, E NAO NO `Zerar` ============================
		// O `ZerarSemente` (passo 3) ja sorteou o universo novo NA MEMORIA; gravar la seria escrever
		// um arquivo que a vassoura do passo 4 apagaria em seguida. Entao a gravacao e esta linha, com
		// a pasta ja limpa e ja recriada.
		//
		// E ela nao pode faltar: sem arquivo, o proximo boot leria "pasta vazia = mundo novo" e
		// sortearia uma TERCEIRA semente -- e as contas criadas entre o wipe e o reinicio apontariam
		// pra zonas de um universo que deixou de existir. E o mesmo motivo pelo qual a semente mora no
		// disco em primeiro lugar.
		//
		// AS SECOES 4 A 10 DA BANCADA NAO PASSAM POR AQUI de proposito: elas chamam o `ExecutarLimpeza`
		// direto, e afirmam que a pasta fica so com o `admin.log` depois dele. Quem atravessa o verb
		// inteiro, com o codigo certo, e a secao 11 (`SecaoDosTorneios`).
		SalvarSemente();
		GD.Print($"[limpeza] o mundo novo tem endereco proprio: semente {SeedDoUniverso}");

		// ---------------------------------------------------------- o calendario do mundo novo
		// O MESMO ARGUMENTO, com um custo menor. O `ZerarTorneio` (passo 3) ja marcou o primeiro Torneio
		// da Terra do mundo novo NA MEMORIA, e dali em diante a agenda so vai pro disco quando um torneio
		// comeca ou um admin a remarca. Sem o arquivo, o primeiro reinicio leria "sem agenda = primeiro
		// boot" e remarcaria o torneio a contar DELE, e nao da limpeza. Um primeiro boot de verdade grava
		// a agenda na hora (`CarregarAgenda`); a limpeza, que promete o mesmo estado, tambem.
		SalvarAgenda();

		// A ULTIMA LINHA DO LOG e a que fecha a historia -- e ela cabe porque o `admin.log`
		// sobrevive. Escrita pelo mesmo funil das outras, com a pasta ja recriada.
		Registrar(adm, $"limpeza concluida: {r.Apagados} arquivo(s) apagado(s), {r.Caiu} conexao(oes) derrubada(s)"
					 + (r.Erros.Count > 0 ? $", {r.Erros.Count} erro(s) de disco" : ""));
	}

	/// <summary>O que a limpeza fez. Existe pra bancada poder afirmar sobre numeros e nao sobre log.</summary>
	private readonly record struct ResultadoDaLimpeza(
		int Caiu, int Zerados, int Apagados, int Poupados, List<string> Erros);

	/// <summary>
	/// A LIMPEZA EM SI -- os quatro passos, na ordem que o cabecalho deste arquivo explica.
	///
	/// SEPARADA DO VERB de proposito: quem confere codigo, prazo e permissao e o
	/// <see cref="AdminLimparServidor"/>; quem apaga e isto. A bancada `--wipeteste` chama ESTE
	/// metodo, e nao uma copia dele -- uma bancada que reimplementasse a ordem testaria a copia, que
	/// e exatamente como a ordem errada continuaria passando.
	///
	/// O `adm` e nulo quando quem chama e a bancada: nao ha ninguem online pra avisar.
	/// </summary>
	private ResultadoDaLimpeza ExecutarLimpeza(ServerPlayer? adm)
	{
		// ---------------------------------------------------------- 1. o portao fecha
		_limpezaEmCurso = true;
		try
		{
			// ------------------------------------------------------ 1b. o campeao deste mundo (2026-10-26)
			// ANTES de todo mundo cair: quem esta online entra com o save de AGORA, e nao com o do ultimo autosave (o portao ja fechou, e o
			// `Drop` nao grava mais). O arquivo dele e POUPADO pela vassoura do passo 4. Ver `GameServer.CampeaoDoWipe.cs` -- o pedido 94.
			GuardarOCampeaoDoWipe();

			// ------------------------------------------------------ 2. todo mundo cai
			int caiu = DerrubarTodoMundoParaALimpeza(adm);

			// ------------------------------------------------------ 3. a memoria
			int zerados = 0;
			foreach (SistemaDoMundo s in _sistemasDoMundo)
			{
				if (s.Preservar) continue;
				try { s.Zerar(); zerados++; }
				catch (Exception e)
				{
					// UM `Zerar` QUE ESTOURA NAO PODE PARAR OS OUTROS: parar no meio deixaria
					// exatamente o estado que este arquivo inteiro existe pra evitar -- metade do
					// mundo lembrado, metade esquecido.
					GD.PushError($"[limpeza] o Zerar de '{s.Nome}' quebrou: {e}");
				}
			}
			// O QUE O MUNDO NOVO PRECISA TER, e nao o que ele precisa esquecer: a colisao refeita e o
			// Porunga de Namek de volta. As duas coisas dependem de TODOS os `Zerar` ja terem rodado --
			// ver o porque de cada uma la.
			RemontarOMundoNovo();

			// ------------------------------------------------------ 4. o disco
			(int apagados, int poupados, List<string> erros) = ApagarAPasta();

			GD.Print($"[limpeza] pronto: {caiu} conexao(oes) derrubada(s), {zerados} sistema(s) zerado(s), "
				   + $"{apagados} arquivo(s) apagado(s), {poupados} poupado(s)");
			foreach (string e in erros) GD.PushWarning("[limpeza] " + e);

			return new ResultadoDaLimpeza(caiu, zerados, apagados, poupados, erros);
		}
		finally
		{
			// SEMPRE DESLIGA. Um portao que fica fechado por causa de uma excecao e um servidor que
			// nunca mais grava nada -- e ninguem descobriria antes de perder um dia de progresso.
			_limpezaEmCurso = false;
		}
	}

	/// <summary>
	/// DERRUBA TODO MUNDO, sem salvar ninguem (o portao ja esta fechado), e esvazia as colecoes de
	/// sessao na mao.
	///
	/// ============================ POR QUE ESVAZIAR NA MAO ============================
	/// `peer.Disconnect()` nao derruba na hora: o evento chega no proximo `PollEvents`, e ate la
	/// `_players` continua cheio -- o `Zerar` das construcoes refaria a colisao com jogadores dentro,
	/// e o tique seguinte ainda mandaria snapshot de um mundo que acabou de sumir. Limpando aqui, o
	/// `Drop` que chegar depois cai no ramo curto (`_byPeer.Remove` falha) e nao faz nada.
	///
	/// E O ADMIN CAI TAMBEM, de proposito. Ele nao pode continuar andando: a conta dele nao existe
	/// mais, o personagem dele nao existe mais, e a primeira coisa que qualquer sistema faria com
	/// aquele corpo seria gravar um save novo. "Como se tivesse acabado de rodar pela primeira vez"
	/// inclui nao ter ninguem dentro.
	/// ================================================================================
	/// </summary>
	private int DerrubarTodoMundoParaALimpeza(ServerPlayer? adm)
	{
		int n = 0;

		foreach (ServerPlayer p in Jogadores.ToList())
		{
			Avisar(p, p == adm
				? "limpeza total em curso -- voce sera desconectado."
				: "o servidor foi limpo. Tudo recomeca do zero.");   // (2026-11-26, o pedido 258) sem dizer por quem: era "...foi limpo por um administrador."
			p.Peer?.Disconnect();
			n++;
		}

		// E QUEM ESTA PRESO NA TELA DE SELECAO. Essa gente nao tem `ServerPlayer` -- o laco acima nao
		// a alcanca --, e sem isto ela clicaria num slot e entraria com um personagem apagado.
		foreach (NetPeer preso in _logados.Keys.ToList()) { preso.Disconnect(); n++; }

		// (2026-11-23, o pedido 243) E QUEM ESTA NO MEIO DO LOGIN, esperando a conta da senha (ela roda fora da thread do jogo --
		// `GameServer.LoginForaDoTique.cs`): sem isto a conta ficaria pronta depois da limpeza e ele entraria sem ter caido. E a fila
		// da gravacao periodica esvazia junto: os corpos que ela anotou nao existem mais (`GameServer.GravacaoPeriodica.cs`).
		foreach (NetPeer noMeio in _loginsEmCurso.Keys.ToList()) { noMeio.Disconnect(); n++; }
		_loginsEmCurso.Clear();
		_aGravar.Clear();

		_players.Clear();
		_byPeer.Clear();
		_contas.Clear();
		_logados.Clear();
		_zones.Clear();
		return n;
	}

	/// <summary>
	/// APAGA A PASTA -- tudo o que nenhum inscrito marcou como <see cref="SistemaDoMundo.Preservar"/>.
	///
	/// ============================ O ALVO E A PASTA, E NAO UMA LISTA DE NOMES ============================
	/// E a perna 1 do cabecalho, e e ela que faz esta limpeza nao apodrecer. Um sistema de
	/// persistencia que nascer amanha vai gravar dentro desta pasta (nao ha outra: `_store.Pasta` e o
	/// unico diretorio que o servidor cria) e vai sumir daqui sem ninguem ter tocado neste metodo.
	///
	/// E cobre o que uma lista nunca cobriria: o `.tmp` orfao de uma escrita atomica interrompida por
	/// uma queda do processo.
	/// ================================================================================================
	///
	/// APAGA ARQUIVO A ARQUIVO em vez de `Directory.Delete(recursive)` por uma razao pratica: um
	/// arquivo aberto noutro programa (o dono espiando o `mundo.json` no editor) faria o delete da
	/// pasta inteira falhar e **nada** seria apagado. Assim, o que da pra apagar e apagado e o que
	/// resistiu e nomeado no log.
	/// </summary>
	private (int Apagados, int Poupados, List<string> Erros) ApagarAPasta()
	{
		var erros = new List<string>();
		int apagados = 0, poupados = 0;
		if (_store == null) return (0, 0, erros);

		foreach (string caminho in _store.TodosOsArquivos().ToList())
		{
			string nome = System.IO.Path.GetFileName(caminho);
			if (_sistemasDoMundo.Any(s => s.Preservar && s.Meu(nome))) { poupados++; continue; }

			try { System.IO.File.Delete(caminho); apagados++; }
			catch (Exception e) { erros.Add($"nao apaguei '{nome}': {e.Message}"); }
		}

		// A PASTA VOLTA A EXISTIR na hora, e nao no proximo save: o `Registrar` de baixo escreve
		// nela, e `AccountStore.Gravar` so a cria no caminho de gravar uma conta.
		try { System.IO.Directory.CreateDirectory(_store.Pasta); }
		catch (Exception e) { erros.Add($"nao recriei a pasta: {e.Message}"); }

		return (apagados, poupados, erros);
	}

	// =====================================================================
	// O PROXIMO MUNDO (2026-12-11, o pedido 369)
	// =====================================================================
	/// <summary>
	/// ============================ O PROXIMO MUNDO (2026-12-11, o pedido 369) ============================
	/// O dono: *"faca q ao clicar pra dar wipe no jogo, o adm ja pode configurar umas coisas previamente pro proximo wipe : se vai ter
	/// campeao do wipe, se vai ter bp inicial, se vai ter raca aleatoria ou nao, se a saga do freeza vegeta ja comeca skipada entao o jogo
	/// comecaria sem planeta vegeta etc."*. QUATRO ESCOLHAS, e o padrao de cada uma e "como hoje" (o `default` do <see cref="ProximoMundo"/>):
	///   * o CAMPEAO DO WIPE (o pedido 94): sim (hoje) ou nao -- o mundo novo comeca sem campeao, e o guardado de antes sai junto;
	///   * o BP INICIAL DE RACA E CLASSE (o pedido 323): como hoje, ligado ou desligado;
	///   * as RACAS DOS PERSONAGENS NOVOS (o modo do `servidor.json`): como hoje, aleatorias ou escolhidas;
	///   * o PLANETA VEGETA: existe (hoje) ou nao -- a saga do Freeza nele ja comeca pulada, consumada como no fim de sempre dela (o Freeza
	///     venceu), e o mundo novo nasce sem o planeta.
	/// As portas: o cartao "O proximo mundo" da Zona de Perigo da aba Admin (antes do "Preparar limpeza") e o `/nextworld` do chat, pelo
	/// verb <see cref="VerboDoProximoMundo"/>. O `servidor.json` guarda as escolhas (um reinicio entre escolher e limpar nao as perde); a
	/// previa as mostra (o "como hoje" nao vira linha), e a confirmacao so vale com as que a previa mostrou. VALEM UMA LIMPEZA: a que as usa
	/// as devolve ao "como hoje" -- o BP inicial e o modo escolhidos ficam, como a configuracao do servidor que eles sao.
	/// ==========================================================================================================
	/// </summary>
	internal const string VerboDoProximoMundo = "admin_proximo_mundo";

	/// <summary>As escolhas. O `default` e o "como hoje": o campeao guardado, o BP inicial e o modo como estao, e o Planeta Vegeta de pe.</summary>
	private readonly record struct ProximoMundo(bool SemCampeao, bool? BpInicial, Jandirus.Core.Races.ModoDeRacas? Racas, bool SemPlanetaVegeta);

	/// <summary>As escolhas de agora, lidas do `servidor.json` no boot (<see cref="CarregarProximoMundo"/>).</summary>
	private static ProximoMundo _proximoMundo;

	/// <summary>Ja lidas do arquivo neste processo? Antes disso, gravar o arquivo nao pode escrever o "como hoje" por cima delas.</summary>
	private static bool _proximoMundoLido;

	/// <summary>As escolhas que a previa de agora mostrou -- a confirmacao so vale com elas.</summary>
	private ProximoMundo _proximoMundoDaPrevia;

	/// <summary>O elo da saga que destroi o Planeta Vegeta (o Freeza do `npcs.json`).</summary>
	private const string EloDoPlanetaVegeta = "freeza_vegeta";

	/// <summary>As chaves do verb, na ordem do cartao e da resposta.</summary>
	internal static readonly string[] ChavesDoProximoMundo = ["campeao", "bp", "aleatorias", "vegeta"];

	/// <summary>As escolhas em texto, na ordem das chaves: "1", "0" ou "-" (como hoje). O campeao e o Vegeta so tem o sim e o nao.</summary>
	private static string[] ValoresDoProximoMundo(ProximoMundo m) =>
	[
		m.SemCampeao ? "0" : "1",
		m.BpInicial is { } bp ? (bp ? "1" : "0") : "-",
		m.Racas is { } racas ? (racas == Jandirus.Core.Races.ModoDeRacas.Aleatorio ? "1" : "0") : "-",
		m.SemPlanetaVegeta ? "0" : "1",
	];

	/// <summary>As de agora, em texto -- o robo `--diagipecustos` confere o cartao contra elas.</summary>
	internal static string[] EscolhasDoProximoMundo => ValoresDoProximoMundo(_proximoMundo);

	/// <summary>A frase de uma escolha -- a mesma no cartao, na resposta do chat e na previa da limpeza.</summary>
	internal static string FraseDoProximoMundo(string qual, string valor) => (qual, valor) switch
	{
		("campeao", "0") => "Campeão do wipe: não -- o próximo mundo começa sem campeão, e o guardado é apagado.",
		("campeao", _) => "Campeão do wipe: sim -- o mais forte deste mundo vira o chefe secreto do próximo.",
		("bp", "1") => "BP inicial de raça e classe no próximo mundo: ligado.",
		("bp", "0") => "BP inicial de raça e classe no próximo mundo: desligado -- todo personagem novo nasce com 10 de BP.",
		("bp", _) => "BP inicial de raça e classe no próximo mundo: como hoje.",
		("aleatorias", "1") => "Raças dos personagens novos no próximo mundo: aleatórias.",
		("aleatorias", "0") => "Raças dos personagens novos no próximo mundo: cada jogador escolhe a sua.",
		("aleatorias", _) => "Raças dos personagens novos no próximo mundo: como hoje.",
		("vegeta", "0") => "Planeta Vegeta: não existe -- o próximo mundo começa com a saga do Freeza no Planeta Vegeta já pulada.",
		_ => "Planeta Vegeta: existe -- a saga do Freeza no Planeta Vegeta começa do começo.",
	};

	/// <summary>As quatro frases, na ordem do cartao.</summary>
	private static List<string> FrasesDoProximoMundo(ProximoMundo m)
	{
		string[] v = ValoresDoProximoMundo(m);
		return [.. ChavesDoProximoMundo.Select((qual, i) => FraseDoProximoMundo(qual, v[i]))];
	}

	/// <summary>As escolhas gravadas neste `servidor.json` -- "como hoje" sem o arquivo ou sem os campos.</summary>
	private static void CarregarProximoMundo(string caminho)
	{
		ConfiguracaoDoServidor c = new();
		try
		{
			if (System.IO.File.Exists(caminho))
				c = System.Text.Json.JsonSerializer.Deserialize<ConfiguracaoDoServidor>(System.IO.File.ReadAllText(caminho)) ?? new();
		}
		catch (Exception e) { GD.PushWarning($"[server] {NomeDoArquivoDoServidor} ilegivel ({e.Message}) -- o proximo mundo fica como hoje"); }
		_proximoMundo = new ProximoMundo(c.ProximoMundoSemCampeao, c.ProximoMundoBpInicial,
			c.ProximoMundoRacas is { Length: > 0 } racas ? ModoDoTexto(racas) : null, c.ProximoMundoSemPlanetaVegeta);
		_proximoMundoLido = true;
		if (_proximoMundo != default) GD.Print($"[server] o proximo mundo: {string.Join(" | ", FrasesDoProximoMundo(_proximoMundo))}");
	}

	/// <summary>
	/// O `admin_proximo_mundo`. Sem argumento responde as quatro escolhas: no chat, e pelas escolhas (os quatro valores, na ordem das
	/// chaves) no cartao. Com a chave e o valor ("vegeta 0"), muda uma, grava o `servidor.json` e responde a nova. Os outros admins leem a
	/// mudanca pelo aviso do funil (`AvisarOsOutrosAdmins`).
	/// </summary>
	private void AdminProximoMundo(ServerPlayer adm, string arg)
	{
		string[] partes = arg.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (partes.Length == 0)
		{
			foreach (string frase in FrasesDoProximoMundo(_proximoMundo)) Avisar(adm, frase);
			MandarEscolhas(adm, VerboDoProximoMundo, ValoresDoProximoMundo(_proximoMundo));
			return;
		}
		int qual = Array.IndexOf(ChavesDoProximoMundo, partes[0].ToLowerInvariant());
		string valor = partes.Length == 2 ? partes[1] : "";
		if (qual < 0 || valor is not ("1" or "0" or "-"))
		{
			Avisar(adm, "use: admin_proximo_mundo <campeao|bp|aleatorias|vegeta> <1|0|->");
			return;
		}
		bool? sim = valor == "-" ? null : valor == "1";
		_proximoMundo = qual switch
		{
			0 => _proximoMundo with { SemCampeao = sim == false },
			1 => _proximoMundo with { BpInicial = sim },
			2 => _proximoMundo with { Racas = sim is { } a ? (a ? Jandirus.Core.Races.ModoDeRacas.Aleatorio : Jandirus.Core.Races.ModoDeRacas.Padrao) : null },
			_ => _proximoMundo with { SemPlanetaVegeta = sim == false },
		};
		GravarConfiguracaoDoServidor();
		string nova = FraseDoProximoMundo(ChavesDoProximoMundo[qual], ValoresDoProximoMundo(_proximoMundo)[qual]);
		GD.Print($"[server] o proximo mundo: {nova} (por {adm.Name}, {adm.Conta})");
		Avisar(adm, nova);
		MandarEscolhas(adm, VerboDoProximoMundo, EscolhasDoProximoMundo);
	}

	/// <summary>
	/// O MUNDO NOVO COMO O ADMIN O ESCOLHEU, com a pasta ja limpa (o fim do `AdminLimparServidor`): o campeao guardado sai, o BP inicial e o
	/// modo das racas viram os escolhidos, e o Planeta Vegeta ja nasce destruido. E as escolhas voltam ao "como hoje": valem UMA limpeza.
	/// </summary>
	private void AplicarOProximoMundo(ProximoMundo m)
	{
		if (m == default) return;
		if (m.SemCampeao) DescartarOCampeaoDoWipe();
		if (m.BpInicial is { } bp) BpInicialDeRacaEClasse = bp;
		if (m.Racas is { } racas) ModoDeRacas = racas;
		if (m.SemPlanetaVegeta) PularASagaDoPlanetaVegeta();
		_proximoMundo = default;
		GravarConfiguracaoDoServidor();
		GD.Print($"[limpeza] o mundo novo como o admin escolheu: {string.Join(" | ", FrasesDoProximoMundo(m))}");
	}

	/// <summary>
	/// A SAGA DO FREEZA NO PLANETA VEGETA JA COMECA PULADA, e o mundo novo nasce sem o planeta. O elo fica como no fim de sempre dele quando
	/// o Freeza vence (o `GanchoDeDestruicao`: disparado, condenado, consumado, o chefe consumido), e o planeta entra no livro dos mortos ja
	/// destruido, com a janela do rescaldo fechada como no boot (`CarregarPlanetasMortos`) -- sem agonia, sem explosao no ceu, sem anuncio e
	/// sem vilao solto (o Freeza de Vegeta nao fica solto: `ViloesSoltos.DoElo`). A saga seguinte (o Raditz na Terra) pode comecar
	/// (`Sagas.PodeComecar`), e o povoamento, as esferas e o mapa do universo leem o planeta morto pelas perguntas de sempre. Grava os dois
	/// livros: a vassoura acabou de apagar os arquivos deles.
	/// </summary>
	private void PularASagaDoPlanetaVegeta()
	{
		Jandirus.Core.Npc.EloDaSaga? elo = Array.Find(_cadeia, x => x.Id == EloDoPlanetaVegeta);
		Jandirus.Core.Npc.EstadoDoElo? est = _sagas.Do(EloDoPlanetaVegeta);
		if (elo == null || est == null || ChaveDePlaneta.Da(ZoneKey.Premade(elo.Planeta)) is not { } chave)
		{
			GD.PushWarning($"[limpeza] o proximo mundo sem o Planeta Vegeta: a saga '{EloDoPlanetaVegeta}' ou o planeta dela nao existe -- nada pulado");
			return;
		}
		est.Disparou = true;
		est.Condenado = true;
		est.Fase = Jandirus.Core.Npc.FaseDaSaga.Consumada;
		foreach (Jandirus.Core.Npc.ChefeDaSaga ficha in elo.Chefes)
			est.Chefes.Add(new Jandirus.Core.Npc.EstadoDoChefe { Molde = ficha.Molde, Fase = Jandirus.Core.Npc.FaseDoChefe.Consumido });
		var morte = new EstadoDaMorte { Chave = chave.Texto, Nome = elo.Planeta, Fase = FaseDaMorte.Destruido, Motivo = $"saga '{elo.Id}': pulada" };
		FecharAJanelaDoRescaldo(morte);
		_mortos.Por(morte);
		SalvarSagas();
		SalvarPlanetasMortos();
		GD.Print($"[limpeza] o mundo novo comeca sem o Planeta {elo.Planeta}: a saga '{elo.Id}' ja pulada (consumada)");
	}
}
