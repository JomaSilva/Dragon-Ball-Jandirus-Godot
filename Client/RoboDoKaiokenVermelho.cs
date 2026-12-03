using Godot;
using Jandirus.Core.World;
using Jandirus.Server;
using Catalogo = Jandirus.Core.Forms.Catalogo;
using Tarefa = System.Threading.Tasks.Task;
using Tarefas = System.Threading.Tasks;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DO KAIO-KEN VERMELHO (`--diagkaiored`, o pedido 279, 2026-12-01). O dono: *"...personagens ao utilizarem qualquer kaioken
/// (mesmo em blue ou na base) fiquem com a cor do personagem (cabelo, corpo, roupas etc) avermelhado pra mostrar q esta no kaioken, alem da
/// aura vermelha q ja tem no jogo"*.
///
/// NO MUNDO, COM O SERVIDOR DESTE PROCESSO: o Kaio-ken e aceso DE VERDADE (o `Kaioken` de producao, pela janela `KaiokenNoTrailer`), o bit
/// `EntityState.Kaioken` viaja no snapshot e a regua confere que ele chega ao boneco -- o meu e o alheio --, a foto do mundo, o rosto do
/// painel de luta, e tira as fotos que o dono vai ver. A CONTA pixel a pixel no palco isolado, as camadas que nao avermelham, o rastro e a
/// miragem sao da `--diagcorrastro` (`RoboDaCorDoRastro`); aqui e a fiacao do bit ate o boneco. Por grupos:
///   W1-W4, W8, W9. A BASE: nada antes; o meu boneco recebe; a foto do mundo segue a conta; apagou, voltou; o rosto do painel avermelha,
///                  segue a conta exata e volta, refeito uma vez por virada; a aura vermelha continua la.
///   W5.            O BLUE (classe baixa, 50% de ki divino): as camadas do personagem recebem, as coladas do Blue nao; a foto; a volta.
///   W6.            O CORPO ALHEIO (um corpo de foto ao lado): o boneco dele recebe e o meu nao; a foto dele; a volta.
///   W7.            O CORPO QUE JA CHEGA ACESO: nasce e acende no mesmo quadro do servidor, antes de o cliente o conhecer.
/// Regua declarada e nao medida sai FALHA ("SEM MEDIDA") no veredito, e nunca verde. O veredito e a ULTIMA linha.
///
/// O BLUE E SEGURO PELO ROBO: o dreno da forma e em PONTOS de Ki (os de quem tem o BP em que ela libera) e o tanque do corpo de bancada
/// acaba em pouco mais de um segundo. Medido em 2026-12-02 (calibracao `al2`): a forma caiu sozinha ("o Ki acaba e a forma se desfaz")
/// entre a montagem e a primeira foto, e as tres reguas "do Blue" mediram a BASE -- so a W5 reprovou, pela colada que tinha sumido. O
/// tanque e reposto a cada quadro (`_Process`, pelo `PalcoL_SegurarForma` da `--diaglimite`), a forma que cair FICA caida, e a montagem
/// cobra o Blue de pe antes das fotos, no acender e depois de cada foto (`NoBlue`); a W5b conta o AZUL do cabelo na foto de antes.
///
/// A CONTA DA BANCADA E DESCARTAVEL: o `Desmontar` apaga o Kaio-ken, tira os corpos de foto e devolve a forma base, mas a ficha da conta
/// fica com a classe Low-Class, o ki divino desperto e a maestria do Kaio-ken que o palco gravou -- a rodada seguinte ja nasce assim.
///
/// A CONTA ESPERADA E ESCRITA AQUI, A MAO (a cor `1.0, 0.16, 0.10`, a forca 0,7, o ganho 1,7, o piso 0,10 e os pesos da luminancia),
/// e nao lida da producao: `luz = 0,299 r + 0,587 g + 0,114 b; alvo = clamp(cor * (luz * 1,7 + 0,10)); esperado = antes * 0,3 + alvo * 0,7`.
/// NO MUNDO a luz do dia (o `CanvasModulate` da `Iluminacao`) multiplica DEPOIS do shader (medido no proprio `Personagem.gdshader`: o
/// `ff0000` sai `dc0000` ao meio-dia), entao a conta e `durante = luz * Lavar(antes / luz)`, com a luz lida do no a cada foto. A foto do
/// corpo e medida com a aura, a carga, a nebulosa, os raios e as coladas ESCONDIDAS (o vermelho da aura nasce atras e em volta do corpo) e
/// com o HUD escondido; o corpo e a MASCARA "foto com o boneco menos foto com o boneco escondido". O ROSTO do painel mora na camada do HUD,
/// sem luz do mundo: ali a conta e exata (folga 3/255, nenhum pixel fora). As FOTOS PRO DONO saem com tudo aparecendo.
///
/// AS FOTOS: `user://dkaiored-1-base-antes.png`, `-2-base-kaioken`, `-3-blue-antes`, `-4-blue-kaioken`, `-5-o-outro-corpo-aceso` e
/// `-6-o-painel-aceso` (a tela inteira; a 6 tambem com o painel de status ampliado 3x, `-6-o-painel-aceso-ampliado`).
///
///     Godot --path . --janela --resolution 1280x720 --host --rede 13130 --campoteste 8 --horateste 0.5 --semfauna --diagkaiored --raca Saiyan
///         --conta bancada_dkaiored_cn --nome Avermelhado
/// </summary>
public partial class RoboDoKaiokenVermelho : Node
{
	private const string P = "[dkaiored] ";

	// A CONTA ESPERADA (2026-12-01, o pedido 279), escrita a mao: a cor da luz do Kaio-ken, a forca da mistura, o ganho e o piso da
	// luminancia. A constante da producao (`CharacterVisual.RubroDoKaioken`) nao entra aqui -- lendo-a, a regua acompanharia qualquer troca.
	private static readonly Color RubroEsperado = new(1.0f, 0.16f, 0.10f, 0.7f);
	private const double Ganho = 1.7, Piso = 0.10, PesoR = 0.299, PesoG = 0.587, PesoB = 0.114;

	/// <summary>O uniform do rubro e a marca da camada que nao o leva -- os nomes do contrato do pedido.</summary>
	private const string UniformDoRubro = "kaioken", MetaSemRubro = "sem_rubro";

	/// <summary>
	/// A FOLGA DA FOTO DO MUNDO, em 1/255: a foto de antes ja e de 8 bits e a luz divide e multiplica de novo (o erro da conta fica perto de
	/// 2); 6 e o teto que o pedido aceita pro mundo. No ROSTO (sem luz) e a folga da casa, 3.
	/// </summary>
	private const int FolgaDoMundo = 6, FolgaDoRosto = 3;

	/// <summary>Diferenca (no canal que mais mudou, em 1/255) a partir da qual um pixel e do corpo: a foto com ele menos a foto sem ele.</summary>
	private const int LimiarDoCorpo = 6;

	/// <summary>A mascara do rosto, como a do `RoboDaBarra` (0,1 no canal que mais mudou).</summary>
	private const int LimiarDoRosto = 25;

	/// <summary>Quanto um pixel pode mudar entre duas fotos do mesmo estado e ainda contar como parado (o fundo, o corpo na mesma pose).</summary>
	private const int FolgaDeParado = 2;

	/// <summary>
	/// A PARTE DO CORPO QUE PODE SAIR FORA DA CONTA NO MUNDO: 1%. A arte de quase toda folha e de alfa 0 ou 255 (medido em 2026-12-01 nas
	/// folhas de corpo, cabelo e roupa), mas o corpo de foto veste roupa sorteada, e ha roupa com alfa no meio (a `Beerus Inspired Suit`:
	/// 316 pixels) -- ali o pixel e corpo e chao misturados, e a conta por pixel nao o descreve. Mudar a cor ou a forca move quase todos.
	/// </summary>
	private const double ForaToleradaNoMundo = 0.01;

	/// <summary>O minimo de pixels medidos pra regua de foto dizer alguma coisa (o corpo de gente na tela passa de mil).</summary>
	private const int MinimoDeMedidos = 300;

	/// <summary>O multiplicador aceso em todo corpo: o x2 da tecnica, que nao estoura nada.</summary>
	private const double Vezes = 2;

	/// <summary>A classe e a maestria divina que o Blue aceita com o Kaio-ken (a regra do Core, `Kaioken.VetoDaForma`).</summary>
	private const string Baixa = "Low-Class";
	private const double MaestriaDivina = 50;

	/// <summary>
	/// O minimo de pixels AZUIS na foto de antes do Blue (ver `PixelsAzuis`): o cabelo tingido. Medido em 2026-12-02 (calibracao `al4`, a
	/// primeira com o Blue de pe): 1539 px no Blue e 0 na base -- o piso fica longe dos dois. O numero sai no detalhe da W5b em toda
	/// rodada, e o da base numa nota.
	/// </summary>
	private const int MinimoDeAzuis = 200;

	/// <summary>Os filhos do corpo que desenham em volta dele e mudam com o Kaio-ken (ou sozinhos): escondidos na foto de MEDIDA.</summary>
	private static readonly string[] NosQueTapamOCorpo = ["Aura", "Carga", "Nebulosa", "Raios", "Rastro"];

	private static readonly string[] FotosDoDono =
		["1-base-antes", "2-base-kaioken", "3-blue-antes", "4-blue-kaioken", "5-o-outro-corpo-aceso", "6-o-painel-aceso"];

	/// <summary>AS REGUAS, todas declaradas aqui: a que nao rodar (a fase dela foi cortada por uma montagem que reprovou) sai FALHA no veredito.</summary>
	private static readonly (string Id, string Nome)[] Reguas =
	[
		("W1", "ANTES DE ACENDER, NADA: toda camada do meu boneco e todo espelho do rosto do painel tem o rubro em zero"),
		("W2", "ACENDEU NA BASE, O MEU BONECO RECEBE: em ate 1 s toda camada do personagem tem (1.0, 0.16, 0.10, 0.7)"),
		("W3", "A FOTO DO MUNDO NA BASE: o corpo segue luz * Lavar(antes / luz) (aura e carga escondidas, folga 6/255)"),
		("W4", "APAGOU NA BASE, VOLTOU: o rubro em zero em ate 1 s e a foto do corpo e a de antes"),
		("W5", "NO BLUE AS CAMADAS RECEBEM: o personagem com o rubro, as coladas do Blue em zero"),
		("W5b", "NO BLUE, A FOTO: o corpo (o cabelo azul incluso) segue a conta"),
		("W5c", "NO BLUE, APAGOU: o rubro em zero e a foto volta a de antes"),
		("W6", "O CORPO ALHEIO RECEBE: o boneco dele avermelha e o meu (e o rosto) continua em zero"),
		("W6b", "O CORPO ALHEIO, A FOTO: o corpo dele segue a conta"),
		("W6c", "O CORPO ALHEIO APAGOU: o rubro dele em zero e a foto dele volta"),
		("W7", "O CORPO QUE JA CHEGA ACESO: desde o primeiro quadro na tela as camadas dele tem o rubro"),
		("W8", "O ROSTO DO PAINEL AVERMELHA: os espelhos com o rubro em ate 1 s, refeito uma vez so"),
		("W8b", "O ROSTO DO PAINEL, A FOTO: segue a conta exata (folga 3/255, nenhum pixel fora)"),
		("W8c", "O ROSTO DO PAINEL VOLTA: rubro em zero, a foto de antes e mais um refeito so"),
		("W9", "A AURA VERMELHA CONTINUA LA: `Aura.NoKaioken` e o desenho do Kaio-ken a vista"),
	];

	private int _ok, _falhou, _eu;
	private readonly HashSet<string> _medidas = [];
	private readonly HashSet<string> _fotosGravadas = [];

	/// <summary>Os corpos em que o robo acendeu o Kaio-ken (o registro de buffs do servidor nao se limpa sozinho) e os corpos de foto que criou.</summary>
	private readonly HashSet<int> _acesos = [];
	private bool _forjou;

	/// <summary>A FORMA QUE O ROBO SEGURA (vazio: nenhuma), e se ela caiu desde que ele a segura -- ver "O BLUE E SEGURO PELO ROBO", no cabecalho.</summary>
	private string _formaSegura = "";
	private bool _aFormaCaiu;

	private static GameClient? C => GameClient.Instance;
	private static GameServer? S => GameServer.Instance;
	private static double Agora => Time.GetTicksMsec() / 1000.0;

	private void Afirmar(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _ok++; GD.Print($"{P}  OK   {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _falhou++; GD.Print($"{P}  FALHA   {nome}   [{detalhe}]"); }
	}

	/// <summary>Uma guarda de palco: o que tem de estar de pe pra regua seguinte medir alguma coisa. Reprovada, conta como falha.</summary>
	private bool Montagem(string nome, bool cond, string detalhe = "")
	{
		Afirmar($"(montagem) {nome}", cond, detalhe);
		return cond;
	}

	private void Regua(string id, bool cond, string detalhe)
	{
		_medidas.Add(id);
		Afirmar($"{id}. {Array.Find(Reguas, r => r.Id == id).Nome}", cond, detalhe);
	}

	private static void Nota(string texto) => GD.Print($"{P}  --   {texto}");

	public override void _Ready() => _ = Rodar();

	/// <summary>
	/// O TANQUE CHEIO A CADA QUADRO enquanto o robo segura uma forma. A QUE CAIU FICA CAIDA: o `PalcoL_SegurarForma` a poria de volta, e a
	/// regua mediria um Blue que piscou no meio -- por isso a pergunta antes da chamada, e a marca que a montagem cobra (`NoBlue`).
	/// </summary>
	public override void _Process(double delta)
	{
		if (_formaSegura.Length == 0 || _eu == 0 || S is not { } srv) return;
		if (srv.FormaDoCorpoDeTeste(_eu) != _formaSegura) { _aFormaCaiu = true; return; }
		srv.PalcoL_SegurarForma(_eu, _formaSegura);
	}

	private async Tarefa Rodar()
	{
		try { await Percurso(); }
		catch (Exception e)
		{
			Montagem("o roteiro correu ate o fim sem excecao", false, $"{e.GetType().Name}: {e.Message}");
			GD.Print(e.ToString());
		}
		finally { Desmontar(); }
		Fechar();
	}

	/// <summary>Apaga o Kaio-ken de todo corpo que o robo acendeu, tira os corpos de foto, devolve a forma base e o que estava escondido.</summary>
	private void Desmontar()
	{
		_formaSegura = "";
		if (S is { } srv)
		{
			foreach (int id in _acesos) srv.PalcoV30_ApagarOKaioken(id);
			if (_forjou) srv.LimparAFoto();
			if (_eu != 0)
			{
				srv.PalcoL_Forma(_eu, Catalogo.IdBase);
				srv.InteiroNaFoto(_eu);
			}
		}
		if (Hud.Instancia is { } hud && IsInstanceValid(hud))
		{
			hud.Visible = true;
			PainelDeLuta p = hud.PainelDeLutaDeTeste;
			if (IsInstanceValid(p))
			{
				p.Rosto.Visible = true;
				if (p.GetNodeOrNull<Control>("Risco") is { } risco) risco.Visible = true;
			}
		}
	}

	private void Fechar()
	{
		foreach ((string id, string nome) in Reguas)
			if (!_medidas.Contains(id)) Afirmar($"{id}. {nome}", false, "SEM MEDIDA: a fase dela nao rodou");
		// O VEREDITO NA ULTIMA LINHA: e com ele que a regex de fim do lancador casa
		GD.Print(_falhou == 0 ? $"{P}===== TUDO OK ({_ok} reguas) =====" : $"{P}===== {_falhou} FALHA(S) =====");
		GetTree().Quit(_falhou == 0 ? 0 : 1);
	}

	// =====================================================================
	// O ROTEIRO
	// =====================================================================
	private async Tarefa Percurso()
	{
		// AS REGUAS DE PIXEL PRECISAM DE JANELA: headless nao desenha (a guarda da `--diagcorrastro`)
		if (!Montagem("a janela desenha (nao e headless)", DisplayServer.GetName() != "headless", $"servidor de tela `{DisplayServer.GetName()}`")) return;
		bool pronto = await Ate(() => C is { Connected: true, LocalId: > 0 } && World.Instancia?.PosicaoLocal != null && Hud.Instancia != null
									  && World.Instancia?.CorpoDeTeste(C!.LocalId) != null, 60);
		if (!Montagem("em 60 s o cliente conectou, o mundo nasceu, o meu corpo esta na tela e o HUD esta de pe", pronto)) return;
		// ESTE MUNDO E MEU? Com a porta tomada o `--host` nao vira servidor e o cliente entra no mundo de OUTRA sessao (a guarda do `RoboDaBarra`).
		if (!Montagem("o servidor deste mundo roda neste processo (o `--host` subiu)", S is { Running: true }, "porta tomada: nada foi forcado")) return;
		GameClient cli = C!;
		GameServer srv = S!;
		_eu = cli.LocalId;

		// O AQUECIMENTO ANTES DE TUDO: o ensaio dos efeitos caindo no meio de uma foto troca o quadro (a licao do `RoboDoTempoParado`)
		bool aquecido = await Ate(() => Aquecimento.Terminou && Aquecimento.Ensaiou, 45);
		if (!Montagem("em 45 s o aquecimento terminou e ensaiou", aquecido,
					  $"terminou {Aquecimento.Terminou}, ensaiou {Aquecimento.Ensaiou}"))
			return;
		// O MEIO-DIA DA ZONA E O CEU LIMPO, e a espera da `RoboDaPupilaDoGrade3`: dois segundos seguidos sem clima e sem noite na tela
		srv.CravarMeioDiaDaVariedade(_eu);
		Iluminacao? ceu = World.Instancia!.GetNodeOrNull<Iluminacao>("Iluminacao");
		double desde = -1;
		bool claro = await Ate(() =>
		{
			if (ceu is not { TempoQueFaz.Ativo: false } || Iluminacao.ForcaDaNoite() > 0.05f) desde = -1;
			else if (desde < 0) desde = Agora;
			return desde >= 0 && Agora - desde >= 2;
		}, 30);
		if (!Montagem("o ceu esta limpo e de dia na tela ha 2 s", claro,
					  $"ceu {(ceu is { TempoQueFaz.Ativo: false } ? "limpo" : "com clima")}, noite {Iluminacao.ForcaDaNoite():0.00}"))
			return;
		// O MUNDO QUE NASCE: a fila do povoamento da zona esvazia (corpo que chega e desenho novo no meio de uma foto)
		bool vazia = await Ate(() => srv.PorNascerNoPovoamentoDeTeste == 0, 40);
		if (!Montagem("em 40 s a fila do povoamento da zona esvaziou", vazia,
					  $"{srv.PorNascerNoPovoamentoDeTeste} corpo(s) ainda na fila; janela {GetViewport().GetVisibleRect().Size}"))
			return;

		await ABase(cli, srv);
		await OBlue(cli, srv);
		await OCorpoAlheio(cli, srv);
		await OQueChegaAceso(srv);

		var faltam = FotosDoDono.Where(f => !_fotosGravadas.Contains(f)).ToList();
		Montagem("as seis fotos pro dono foram gravadas nesta rodada", faltam.Count == 0,
				 faltam.Count == 0 ? string.Join(", ", FotosDoDono.Select(f => $"dkaiored-{f}.png")) : "faltam: " + string.Join(", ", faltam));
	}

	// =====================================================================
	// W1-W4, W8, W9 -- a base
	// =====================================================================
	/// <summary>
	/// A BASE. Prende a linha nova do `World.MarcarKaioken` pro corpo LOCAL (W2), o `CharacterVisual.Kaioken`/`Avermelhar`/`RubroDa` no
	/// mundo (W2-W4), e o rubro do rosto do painel: o campo `Rubro` do `CamadaDeFrente`, a `PilhaDeFrente`, a `AssinaturaDeFrente` e o
	/// `TingirEspelho` (W8).
	/// </summary>
	private async Tarefa ABase(GameClient cli, GameServer srv)
	{
		if (!await Montar(cli, srv, Catalogo.IdBase)) return;
		if (MeuCorpo() is not { } corpo || VisualDe(corpo) is not { } vis || Hud.Instancia?.PainelDeLutaDeTeste is not { } p)
		{
			Montagem("(base) o meu corpo, o boneco dele e o painel de luta existem", false, "algum dos tres e nulo");
			return;
		}
		RostoNoPainel rosto = p.Rosto;

		bool assentou = await RostoParado(rosto, 6);
		if (!Montagem("(base) o rosto do painel parou de se refazer por 1 s", assentou, $"refeito {rosto.RefeitosDeTeste} vez(es)")) return;

		// ---- W1: antes de acender ----
		Leitura antes = LerORubro(vis, aceso: false);
		Leitura rostoAntes = LerORosto(rosto, aceso: false);
		Regua("W1", antes.Personagem >= 3 && antes.TodasCertas && rostoAntes.Personagem >= 3 && rostoAntes.TodasCertas,
			  $"boneco: {antes}; rosto: {rostoAntes}");

		// ---- as fotos de antes ----
		await FotoDoDono("1-base-antes");
		(FotoDoCorpo? a, FotoDoCorpo? b) = await DuasFotosDeAntes(srv, _eu, corpo, vis, "(base)");
		Foto? rostoA = await FotoDoRosto(p, comRosto: true), rostoB = await FotoDoRosto(p, comRosto: true);
		Foto? rostoSem = await FotoDoRosto(p, comRosto: false);
		if (a == null || b == null) return;
		Nota($"(base) {PixelsAzuis(a)} px azuis na foto de antes (o piso da W5b, no Blue, e {MinimoDeAzuis})");
		bool rostos = rostoA != null && rostoB != null && rostoSem != null;
		if (!Montagem("(base) as fotos do rosto sairam (com ele duas vezes, e sem ele)", rostos, rostos ? "" : "headless nao renderiza: suba com janela"))
			return;
		Rect2I janela = NaFoto(rostoA!, NaTela(rosto));

		// ---- acende ----
		int refeitos0 = rosto.RefeitosDeTeste;
		bool aceso = Acender(srv, _eu);
		if (!Montagem("(base) o servidor acendeu o Kaio-ken no meu corpo", aceso, $"servidor {srv.PalcoV30_Kaioken(_eu)}")) return;
		double t0 = Agora, tCorpo = -1, tRosto = -1;
		int refeitosNaVirada = -1;
		while (Agora - t0 <= 1.0 && (tCorpo < 0 || tRosto < 0))
		{
			if (tCorpo < 0 && LerORubro(vis, aceso: true) is { Personagem: >= 3, TodasCertas: true }) tCorpo = Agora - t0;
			if (tRosto < 0 && LerORosto(rosto, aceso: true) is { Personagem: >= 3, TodasCertas: true })
			{
				tRosto = Agora - t0;
				refeitosNaVirada = rosto.RefeitosDeTeste - refeitos0;
			}
			if (tCorpo < 0 || tRosto < 0) await Quadros(1);
		}
		Leitura acesa = LerORubro(vis, aceso: true);
		// NA BASE O SAIYAJIN VIVO NAO VESTE NADA QUE NAO SEJA ELE: sem colada, sem aureola, sem barco, sem silhueta de cena -- nenhuma marcada
		Regua("W2", tCorpo >= 0 && acesa.Marcadas == 0,
			  $"{(tCorpo >= 0 ? $"em {tCorpo:0.00} s" : "NAO em 1 s")}: {acesa}");

		await Segundos(1.0);
		int refeitosParado = rosto.RefeitosDeTeste - refeitos0;
		Leitura rostoAceso = LerORosto(rosto, aceso: true);
		Regua("W8", tRosto >= 0 && refeitosNaVirada == 1 && refeitosParado == 1,
			  $"{(tRosto >= 0 ? $"em {tRosto:0.00} s" : "NAO em 1 s")}: {rostoAceso}; refeito {refeitosNaVirada} vez(es) na virada e "
			  + $"{refeitosParado} depois de 1 s parado aceso");

		// ---- W9: a aura vermelha ----
		bool aura = await Ate(() => AuraDoKaiokenAVista(corpo), 1.0);
		Regua("W9", aura, DescreverAAura(corpo));

		await FotoDoDono("2-base-kaioken");
		await FotoDoDono("6-o-painel-aceso", ampliarOPainel: true);

		// ---- W3: a foto do mundo ----
		FotoDoCorpo? d = await FotoDeDurante(srv, _eu, corpo, vis, a.Pose, aceso: true, "(base, aceso)");
		if (d != null)
		{
			Medida m = CompararCorpo(a, b, d, avermelhado: true, FolgaDoMundo);
			Regua("W3", SegueAConta(m), $"luz antes {Rgb(a.Luz)}, durante {Rgb(d.Luz)}; {m}");
		}
		else Regua("W3", false, "a foto de durante nao saiu (ver a montagem acima)");

		// ---- W8b: a foto do rosto ----
		Foto? rostoD = await FotoDoRosto(p, comRosto: true);
		if (rostoD != null)
		{
			Medida m = CompararRosto(rostoA!, rostoB!, rostoSem!, rostoD, janela, avermelhado: true);
			Regua("W8b", RostoSegueAConta(m), $"janela {janela}; {m}");
		}
		else Regua("W8b", false, "a foto do rosto aceso nao saiu");

		// ---- apaga ----
		srv.PalcoV30_ApagarOKaioken(_eu);
		double t1 = Agora, tVolta = -1, tVoltaRosto = -1;
		while (Agora - t1 <= 1.0 && (tVolta < 0 || tVoltaRosto < 0))
		{
			if (tVolta < 0 && LerORubro(vis, aceso: false) is { Personagem: >= 3, TodasCertas: true }) tVolta = Agora - t1;
			if (tVoltaRosto < 0 && LerORosto(rosto, aceso: false) is { Personagem: >= 3, TodasCertas: true }) tVoltaRosto = Agora - t1;
			if (tVolta < 0 || tVoltaRosto < 0) await Quadros(1);
		}
		FotoDoCorpo? e = await FotoDeDurante(srv, _eu, corpo, vis, a.Pose, aceso: false, "(base, apagado)");
		if (e != null)
		{
			Medida m = CompararCorpo(a, b, e, avermelhado: false, FolgaDoMundo);
			Regua("W4", tVolta >= 0 && VoltouAoDeAntes(m),
				  $"{(tVolta >= 0 ? $"zero em {tVolta:0.00} s" : $"NAO zerou em 1 s: {LerORubro(vis, aceso: false)}")}; {m}");
		}
		else Regua("W4", false, $"a foto de depois nao saiu; rubro {(tVolta >= 0 ? "zerou" : "NAO zerou")}");

		await Segundos(0.6);
		int refeitosNaVolta = rosto.RefeitosDeTeste - refeitos0;
		Foto? rostoE = await FotoDoRosto(p, comRosto: true);
		if (rostoE != null)
		{
			Medida m = CompararRosto(rostoA!, rostoB!, rostoSem!, rostoE, janela, avermelhado: false);
			Regua("W8c", tVoltaRosto >= 0 && refeitosNaVolta == 2 && RostoVoltou(m),
				  $"{(tVoltaRosto >= 0 ? $"zero em {tVoltaRosto:0.00} s" : $"NAO zerou em 1 s: {LerORosto(rosto, aceso: false)}")}; "
				  + $"refeito {refeitosNaVolta} vez(es) desde o acender (pede 2); {m}");
		}
		else Regua("W8c", false, "a foto do rosto apagado nao saiu");
	}

	// =====================================================================
	// W5 -- o Blue
	// =====================================================================
	/// <summary>
	/// O BLUE de classe baixa com 50% de ki divino (a unica forma que aceita o Kaio-ken). Prende as mesmas linhas da base no corpo
	/// transformado e, nas COLADAS do Blue (a `DeusAzul`, `Catalogo.Coladas`), a marca `sem_rubro` que o `ColadasDaForma` poe pelo
	/// `NovaCamada(..., doPersonagem: false)` e o `!s.HasMeta(MetaSemRubro)` da `RubroDa`.
	/// </summary>
	private async Tarefa OBlue(GameClient cli, GameServer srv)
	{
		if (!await Montar(cli, srv, Catalogo.IdBlue)) return;
		if (MeuCorpo() is not { } corpo || VisualDe(corpo) is not { } vis)
		{
			Montagem("(blue) o meu corpo e o boneco dele existem", false, "nulo");
			return;
		}
		// O BLUE VESTE UMA COLADA (a `DeusAzul`, escrita aqui a mao: e o que a regua das coladas mede)
		bool vestiu = await Ate(() => ColadasDe(vis).Count >= 1, 5);
		if (!Montagem("(blue) o boneco veste a colada do Blue", vestiu, $"{vis.ColadasDeTeste} colada(s) no boneco")) return;
		await Segundos(0.5);
		if (!NoBlue(cli, srv, vis, "antes das fotos")) return;

		await FotoDoDono("3-blue-antes");
		(FotoDoCorpo? a, FotoDoCorpo? b) = await DuasFotosDeAntes(srv, _eu, corpo, vis, "(blue)");
		if (a == null || b == null) return;

		bool aceso = Acender(srv, _eu);
		if (!Montagem("(blue) o servidor acendeu o Kaio-ken no Blue (classe baixa, 50% de ki divino)",
					  aceso && srv.FormaDoCorpoDeTeste(_eu) == Catalogo.IdBlue,
					  $"servidor {srv.PalcoV30_Kaioken(_eu)}, forma \"{srv.FormaDoCorpoDeTeste(_eu)}\""))
			return;
		double t0 = Agora;
		bool chegou = await Ate(() => LerORubro(vis, aceso: true) is { Personagem: >= 3, TodasCertas: true }, 1.0);
		double t = Agora - t0;
		Leitura l = LerORubro(vis, aceso: true);
		HashSet<AnimatedSprite2D> coladas = ColadasDe(vis);
		int coladasMarcadas = coladas.Count(c => c.HasMeta(MetaSemRubro));
		Regua("W5", chegou && coladas.Count >= 1 && l.Marcadas == coladas.Count && coladasMarcadas == coladas.Count,
			  $"{(chegou ? $"em {t:0.00} s" : "NAO em 1 s")}: {l}; {coladas.Count} colada(s) do Blue, {coladasMarcadas} delas marcadas sem rubro");

		await Segundos(0.8);
		await FotoDoDono("4-blue-kaioken");
		FotoDoCorpo? d = await FotoDeDurante(srv, _eu, corpo, vis, a.Pose, aceso: true, "(blue, aceso)");
		bool noBlue = NoBlue(cli, srv, vis, "aceso, depois da foto,");
		if (d != null && noBlue)
		{
			Medida m = CompararCorpo(a, b, d, avermelhado: true, FolgaDoMundo);
			int azuis = PixelsAzuis(a);
			Regua("W5b", SegueAConta(m) && azuis >= MinimoDeAzuis,
				  $"luz antes {Rgb(a.Luz)}, durante {Rgb(d.Luz)}; {azuis} px azuis na foto de antes (piso {MinimoDeAzuis}); {m}");
		}
		else Regua("W5b", false, d == null ? "a foto de durante nao saiu (ver a montagem acima)" : "o corpo saiu do Blue (ver a montagem acima)");

		srv.PalcoV30_ApagarOKaioken(_eu);
		bool zerou = await Ate(() => LerORubro(vis, aceso: false) is { Personagem: >= 3, TodasCertas: true }, 1.0);
		FotoDoCorpo? e = await FotoDeDurante(srv, _eu, corpo, vis, a.Pose, aceso: false, "(blue, apagado)");
		noBlue = NoBlue(cli, srv, vis, "apagado, depois da foto,");
		if (e != null && noBlue)
		{
			Medida m = CompararCorpo(a, b, e, avermelhado: false, FolgaDoMundo);
			Regua("W5c", zerou && VoltouAoDeAntes(m), $"{(zerou ? "zerou em 1 s" : $"NAO zerou: {LerORubro(vis, aceso: false)}")}; {m}");
		}
		else Regua("W5c", false, e == null ? $"a foto de depois nao saiu; rubro {(zerou ? "zerou" : "NAO zerou")}" : "o corpo saiu do Blue (ver a montagem acima)");

		await Montar(cli, srv, Catalogo.IdBase);
	}

	/// <summary>
	/// O BLUE DE PE (uma guarda de palco): o servidor e o cliente na forma, a colada no boneco, e a forma nunca caiu desde que o robo a
	/// segura. Reprovada, a regua seguinte sai FALHA: sem isto ela mediria a base e passaria -- ver "O BLUE E SEGURO PELO ROBO".
	/// </summary>
	private bool NoBlue(GameClient cli, GameServer srv, CharacterVisual vis, string quando)
	{
		string noServidor = srv.FormaDoCorpoDeTeste(_eu);
		int coladas = ColadasDe(vis).Count;
		return Montagem($"(blue) {quando} o corpo esta no Blue: o servidor e o cliente na forma, a colada no boneco, sem ter caido no caminho",
						!_aFormaCaiu && noServidor == Catalogo.IdBlue && cli.Atributos.FormaAtual == Catalogo.Rede(Catalogo.IdBlue) && coladas >= 1,
						$"servidor \"{noServidor}\", cliente forma {cli.Atributos.FormaAtual}, {coladas} colada(s), caiu no caminho: {_aFormaCaiu}");
	}

	/// <summary>
	/// O AZUL DO CABELO DO BLUE NA FOTO DE ANTES: os pixels do corpo (a foto com ele difere da foto sem ele) em que o azul passa do
	/// vermelho em 60/255 ou mais. E o que faz da W5b uma regua DO BLUE: na calibracao `al2` ela mediu a base, de cabelo preto, e passou.
	/// </summary>
	private static int PixelsAzuis(FotoDoCorpo a)
	{
		byte[] com = a.Com.D, sem = a.Sem.D;
		int n = 0;
		for (int i = 0; i + 3 < com.Length; i += 4)
			if (Dif(com, sem, i) > LimiarDoCorpo && com[i + 2] - com[i] >= 60) n++;
		return n;
	}

	// =====================================================================
	// W6 -- o corpo alheio
	// =====================================================================
	/// <summary>
	/// UM CORPO DE FOTO AO LADO (`ForjarCorpoDeFoto`: Saiyajin, aparencia do `AparenciaDeNpc`, sem cerebro -- nao anda), aceso no servidor.
	/// Prende a linha do `World.MarcarKaioken` pro corpo REMOTO: o mesmo metodo, chamado do laco dos remotos.
	/// </summary>
	private async Tarefa OCorpoAlheio(GameClient cli, GameServer srv)
	{
		if (MeuCorpo() is not { } meuCorpo || VisualDe(meuCorpo) is not { } meu || Hud.Instancia?.PainelDeLutaDeTeste is not { } p)
		{
			Montagem("(alheio) o meu corpo, o boneco e o painel existem", false, "nulo");
			return;
		}
		srv.PalcoV30_ApagarOKaioken(_eu);
		// O MEU APAGADO ANTES DA W6: aceso, o vermelho dele seria lido como vazamento do corpo alheio
		bool meuApagado = await Ate(() => !cli.Atributos.KaiokenAceso && LerORubro(meu, aceso: false).TodasCertas, 3);
		if (!Montagem("(alheio) em 3 s o meu Kaio-ken apagou, no cliente e no boneco", meuApagado,
					  $"cliente aceso {cli.Atributos.KaiokenAceso}; servidor {srv.PalcoV30_Kaioken(_eu)}; {LerORubro(meu, aceso: false)}"))
			return;

		const float T = ZoneCollision.TileSize;
		int outro = srv.ForjarCorpoDeFoto(_eu, new Vec2(3 * T, 0), "Outro", 5000, comEscada: false);
		_forjou |= outro != 0;
		bool nasceu = outro != 0 && await Ate(() => CorpoDe(outro) is { } c && VisualDe(c) is { } v && LerORubro(v, aceso: false).Personagem >= 3, 10);
		if (!Montagem("(alheio) o corpo de foto nasceu ao lado e o boneco dele se vestiu (3 camadas ou mais)", nasceu, $"id {outro}")) return;
		await Segundos(1.5);   // a aparencia chega por pacote proprio (`TrocarAparencias`), e a roupa assenta
		Node2D corpo = CorpoDe(outro)!;
		CharacterVisual vis = VisualDe(corpo)!;

		(FotoDoCorpo? a, FotoDoCorpo? b) = await DuasFotosDeAntes(srv, outro, corpo, vis, "(alheio)");
		if (a == null || b == null) return;

		bool aceso = Acender(srv, outro);
		if (!Montagem("(alheio) o servidor acendeu o Kaio-ken no corpo de foto", aceso, $"servidor {srv.PalcoV30_Kaioken(outro)}")) return;
		double t0 = Agora, t = -1;
		Leitura meuNaHora = default, rostoNaHora = default;
		while (Agora - t0 <= 1.0 && t < 0)
		{
			if (LerORubro(vis, aceso: true) is { Personagem: >= 3, TodasCertas: true })
			{
				t = Agora - t0;
				meuNaHora = LerORubro(meu, aceso: false);
				rostoNaHora = LerORosto(p.Rosto, aceso: false);
			}
			else await Quadros(1);
		}
		Regua("W6", t >= 0 && meuNaHora is { Personagem: >= 3, TodasCertas: true } && rostoNaHora is { Personagem: >= 3, TodasCertas: true },
			  $"{(t >= 0 ? $"em {t:0.00} s" : "NAO em 1 s")}: o dele {LerORubro(vis, aceso: true)}; "
			  + (t >= 0 ? $"no mesmo instante o meu {meuNaHora}, o rosto {rostoNaHora}" : "o meu e o rosto nao chegaram a ser lidos"));

		await Segundos(0.8);
		await FotoDoDono("5-o-outro-corpo-aceso");
		FotoDoCorpo? d = await FotoDeDurante(srv, outro, corpo, vis, a.Pose, aceso: true, "(alheio, aceso)");
		if (d != null)
		{
			Medida m = CompararCorpo(a, b, d, avermelhado: true, FolgaDoMundo);
			Regua("W6b", SegueAConta(m), $"luz antes {Rgb(a.Luz)}, durante {Rgb(d.Luz)}; {m}");
		}
		else Regua("W6b", false, "a foto de durante nao saiu (ver a montagem acima)");

		srv.PalcoV30_ApagarOKaioken(outro);
		bool zerou = await Ate(() => LerORubro(vis, aceso: false) is { Personagem: >= 3, TodasCertas: true }, 1.0);
		FotoDoCorpo? e = await FotoDeDurante(srv, outro, corpo, vis, a.Pose, aceso: false, "(alheio, apagado)");
		if (e != null)
		{
			Medida m = CompararCorpo(a, b, e, avermelhado: false, FolgaDoMundo);
			Regua("W6c", zerou && VoltouAoDeAntes(m), $"{(zerou ? "zerou em 1 s" : $"NAO zerou: {LerORubro(vis, aceso: false)}")}; {m}");
		}
		else Regua("W6c", false, $"a foto de depois nao saiu; rubro {(zerou ? "zerou" : "NAO zerou")}");
	}

	// =====================================================================
	// W7 -- o corpo que ja chega aceso
	// =====================================================================
	/// <summary>
	/// O CORPO NASCE E ACENDE NO MESMO QUADRO DO SERVIDOR: as duas chamadas saem juntas, entre dois tiques (o servidor roda no `_Process`
	/// da mesma arvore), entao o primeiro snapshot que o traz ja traz o bit. No cliente o boneco nasce com a `Aura` apagada e o
	/// `MarcarKaioken` do mesmo laco o acende; a camada que se veste DEPOIS (a aparencia chega por pacote proprio) nasce no `NovaCamada` com
	/// o Kaio-ken aceso. Prende a linha do `MarcarKaioken` pro remoto e o `else if (_noKaioken) Avermelhar(s)` do `NovaCamada`.
	/// </summary>
	private async Tarefa OQueChegaAceso(GameServer srv)
	{
		const float T = ZoneCollision.TileSize;
		int novo = srv.ForjarCorpoDeFoto(_eu, new Vec2(-3 * T, 2 * T), "Chegou", 5000, comEscada: false);
		_forjou |= novo != 0;
		bool aceso = novo != 0 && Acender(srv, novo);
		if (!Montagem("(chegada) o corpo de foto nasceu e acendeu no servidor no mesmo quadro", aceso,
					  $"id {novo}, servidor {(novo != 0 ? srv.PalcoV30_Kaioken(novo).ToString() : "-")}"))
			return;

		// O PRIMEIRO QUADRO EM QUE O BONECO EXISTE, e depois um segundo inteiro olhando cada quadro
		bool apareceu = await Ate(() => CorpoDe(novo) != null, 10);
		if (!Montagem("(chegada) o boneco do corpo novo apareceu no cliente em ate 10 s", apareceu)) return;
		double t0 = Agora, tVestido = -1;
		int quadros = 0, comCamada = 0, apagados = 0;
		string primeiro = "", pior = "";
		while (Agora - t0 <= 1.0)
		{
			if (CorpoDe(novo) is { } c && VisualDe(c) is { } v)
			{
				Leitura l = LerORubro(v, aceso: true);
				if (quadros == 0) primeiro = l.ToString();
				quadros++;
				if (l.Personagem > 0)
				{
					comCamada++;
					if (!l.TodasCertas) { apagados++; if (pior.Length == 0) pior = $"aos {Agora - t0:0.00} s: {l}"; }
					else if (tVestido < 0 && l.Personagem >= 3) tVestido = Agora - t0;
				}
			}
			await Quadros(1);
		}
		Regua("W7", apagados == 0 && tVestido >= 0 && tVestido <= 0.5,
			  $"{quadros} quadro(s) olhados em 1 s, {comCamada} com camada, {apagados} com camada do personagem sem o rubro"
			  + (pior.Length > 0 ? $" (o primeiro {pior})" : "") + $"; vestido e aceso (3 camadas ou mais) "
			  + (tVestido >= 0 ? $"aos {tVestido:0.00} s" : "NUNCA") + $"; no primeiro quadro: {primeiro}");
		srv.PalcoV30_ApagarOKaioken(novo);
	}

	// =====================================================================
	// O PALCO
	// =====================================================================
	/// <summary>A classe baixa, os 50% de ki divino e a forma, sem cena, e espera o cliente concordar e o corpo ficar livre da cena.</summary>
	private async Tarefas.Task<bool> Montar(GameClient cli, GameServer srv, string forma)
	{
		_formaSegura = "";   // a troca pedida aqui nao e uma queda
		srv.PalcoV30_ApagarOKaioken(_eu);
		srv.PalcoKV_Corpo(_eu, Baixa, MaestriaDivina);
		string ficou = srv.PalcoL_Forma(_eu, forma);
		_aFormaCaiu = false;
		if (forma != Catalogo.IdBase) _formaSegura = forma;
		ushort rede = Catalogo.Rede(forma);
		bool chegou = await Ate(() => cli.Atributos.FormaAtual == rede && cli.Atributos.Classe == Baixa && cli.KiDivino.Desperto
									  && Math.Abs(cli.KiDivino.Maestria - MaestriaDivina) < 0.5 && !cli.Atributos.KaiokenAceso, 8);
		bool livre = chegou && await Ate(() => !srv.EmCenaDeTeste(_eu) && !Transformacao.PrendendoOCorpo, 30);
		await Segundos(1.0);   // o cabelo e as coladas da forma assentam
		// A FORMA DE AGORA, e nao so a que o palco devolveu ha um segundo: e na espera que o tanque acabava
		string agora = srv.FormaDoCorpoDeTeste(_eu);
		return Montagem($"({forma}) {Baixa}, {MaestriaDivina:0}% de ki divino, em {forma}: o servidor e o cliente concordam, sem cena",
						livre && ficou == forma && agora == forma && cli.Atributos.FormaAtual == rede,
						$"servidor: {ficou}, agora {agora} | cliente: forma {cli.Atributos.FormaAtual} (esperada {rede}), classe {cli.Atributos.Classe}, "
						+ $"ki divino {cli.KiDivino.Maestria:0.0}, Kaio-ken {cli.Atributos.KaiokenAceso}");
	}

	/// <summary>
	/// Acende o Kaio-ken de producao (`KaiokenNoTrailer` -> `Kaioken`, com o veto da forma, a rega do Ki e o grito) e devolve se o servidor
	/// o ve aceso. O `Kaioken` e de LIGA-DESLIGA: aceso, a mesma chamada apagaria -- por isso a pergunta antes.
	/// </summary>
	private bool Acender(GameServer srv, int id)
	{
		if (!srv.PalcoV30_Kaioken(id).Aceso)
		{
			srv.KaiokenNoTrailer(id, Vezes);
			_acesos.Add(id);
		}
		return srv.PalcoV30_Kaioken(id).Aceso;
	}

	private Node2D? MeuCorpo() => CorpoDe(_eu);

	private static Node2D? CorpoDe(int id) => World.Instancia?.CorpoDeTeste(id);

	private static CharacterVisual? VisualDe(Node2D corpo) => corpo.GetNodeOrNull<CharacterVisual>("Visual");

	/// <summary>O rosto parou: nenhum refeito em 1 s, ate o prazo.</summary>
	private async Tarefas.Task<bool> RostoParado(RostoNoPainel rosto, double segundos)
	{
		double fim = Agora + segundos;
		while (Agora < fim)
		{
			int r = rosto.RefeitosDeTeste;
			await Segundos(1.0);
			if (r == rosto.RefeitosDeTeste && rosto.CamadasDeTeste >= 3) return true;
		}
		return false;
	}

	// =====================================================================
	// AS CAMADAS E O UNIFORM
	// =====================================================================
	/// <summary>
	/// O que o robo leu nas camadas: quantas sao do PERSONAGEM (sem a marca `sem_rubro`) e quantas delas tem o rubro esperado; quantas tem a
	/// marca e quantas dessas estao em zero; e as erradas, pro log.
	/// </summary>
	private readonly record struct Leitura(int Personagem, int Certas, int Marcadas, int MarcadasEmZero, string Erradas)
	{
		public bool TodasCertas => Certas == Personagem && MarcadasEmZero == Marcadas;

		// (o `Erradas` e nulo na leitura que nunca foi feita -- o `default` do registro: no ciclo `am1`, 2026-12-02, a W6 de um binario
		// em que o corpo alheio nao avermelhava estourou aqui em vez de reprovar)
		public override string ToString() =>
			$"{Certas}/{Personagem} camada(s) do personagem certas, {MarcadasEmZero}/{Marcadas} marcada(s) sem rubro em zero"
			+ (string.IsNullOrEmpty(Erradas) ? "" : $"; erradas: {Erradas}");
	}

	/// <summary>As camadas do boneco: os `AnimatedSprite2D` filhos com a meta `ordem` (`CharacterVisual.NovaCamada`), visiveis ou nao.</summary>
	private static List<AnimatedSprite2D> Camadas(CharacterVisual vis) =>
		[.. vis.GetChildren().OfType<AnimatedSprite2D>().Where(s => s.HasMeta("ordem") && !s.IsQueuedForDeletion())];

	/// <summary>As camadas que sao as COLADAS da forma: ordem 12 e a folha de uma das coladas que o boneco diz ter (`ColadasNoCorpoDeTeste`).</summary>
	private static HashSet<AnimatedSprite2D> ColadasDe(CharacterVisual vis)
	{
		var folhas = new HashSet<string>(vis.ColadasNoCorpoDeTeste.Select(c => c.Folha));
		return [.. Camadas(vis).Where(s => s.GetMeta("ordem", -1).AsInt32() == 12 && s.SpriteFrames is { } f && folhas.Contains(f.ResourcePath))];
	}

	private static Leitura LerORubro(CharacterVisual vis, bool aceso)
	{
		int personagem = 0, certas = 0, marcadas = 0, emZero = 0;
		var erradas = new List<string>();
		foreach (AnimatedSprite2D s in Camadas(vis))
		{
			Color? r = Rubro(s);
			string nome = $"ordem {s.GetMeta("ordem", -1).AsInt32()} {NomeDaFolha(s.SpriteFrames)}";
			if (s.HasMeta(MetaSemRubro))
			{
				marcadas++;
				if (r is { } z && Zero(z)) emZero++;
				else erradas.Add($"{nome} (marcada) {Texto(r)}");
				continue;
			}
			personagem++;
			if (r is { } c && (aceso ? Igual(c, RubroEsperado) : Zero(c))) certas++;
			else erradas.Add($"{nome} {Texto(r)}");
		}
		return new Leitura(personagem, certas, marcadas, emZero, string.Join(", ", erradas));
	}

	/// <summary>Os espelhos do rosto do painel (os `Sprite2D` da `Pilha` que estao a vista) lidos como camadas do personagem.</summary>
	private static Leitura LerORosto(RostoNoPainel rosto, bool aceso)
	{
		int n = 0, certas = 0;
		var erradas = new List<string>();
		foreach (Sprite2D e in rosto.GetNodeOrNull<Node2D>("Pilha")?.GetChildren().OfType<Sprite2D>() ?? [])
		{
			if (!e.Visible) continue;
			n++;
			Color? r = Rubro(e);
			if (r is { } c && (aceso ? Igual(c, RubroEsperado) : Zero(c))) certas++;
			else erradas.Add($"{NomeDaFolha(e.Texture is AtlasTexture a ? a.Atlas : e.Texture)} {Texto(r)}");
		}
		return new Leitura(n, certas, 0, 0, string.Join(", ", erradas));
	}

	/// <summary>
	/// O UNIFORM `kaioken` do material, ou nulo sem `ShaderMaterial`. O motor devolve um Variant VAZIO pro uniform nunca escrito, e o vazio e
	/// o padrao do shader (`vec4(0.0)`): tudo zero -- e nao o `AsColor()` cru, que da preto opaco.
	/// </summary>
	private static Color? Rubro(CanvasItem s)
	{
		if (s.Material is not ShaderMaterial m) return null;
		Variant v = m.GetShaderParameter(UniformDoRubro);
		return v.VariantType switch
		{
			Variant.Type.Nil => new Color(0, 0, 0, 0),
			Variant.Type.Color => v.AsColor(),
			Variant.Type.Vector4 => new Color(v.AsVector4().X, v.AsVector4().Y, v.AsVector4().Z, v.AsVector4().W),
			_ => null,
		};
	}

	/// <summary>Um uniform de numero do material (o padrao do shader, zero, quando nunca escrito).</summary>
	private static float Uniform(CanvasItem s, string nome) =>
		s.Material is ShaderMaterial m && m.GetShaderParameter(nome) is { VariantType: Variant.Type.Float } v ? v.AsSingle() : 0f;

	private static bool Zero(Color c) => Math.Abs(c.R) <= 1e-4f && Math.Abs(c.G) <= 1e-4f && Math.Abs(c.B) <= 1e-4f && Math.Abs(c.A) <= 1e-4f;

	private static bool Igual(Color c, Color e) =>
		Math.Abs(c.R - e.R) <= 0.001f && Math.Abs(c.G - e.G) <= 0.001f && Math.Abs(c.B - e.B) <= 0.001f && Math.Abs(c.A - e.A) <= 0.001f;

	private static string Texto(Color? c) => c is { } x ? $"({x.R:0.###}, {x.G:0.###}, {x.B:0.###}, {x.A:0.###})" : "sem ShaderMaterial";

	private static string NomeDaFolha(Resource? r) => r?.ResourcePath is { Length: > 0 } c ? c.GetFile().GetBaseName() : "(sem caminho)";

	/// <summary>
	/// NADA MAIS PINTA O CORPO NA FOTO DE MEDIDA: nas camadas do personagem o contorno da forma (`aura`), o do impacto (`contorno`) e o
	/// lampejo (`flash`) estao em zero -- os tres vem DEPOIS do rubro na conta do shader, e a regua de pixel nao os descreve.
	/// </summary>
	private static string SujeiraNoCorpo(CharacterVisual vis)
	{
		var sujo = new List<string>();
		foreach (AnimatedSprite2D s in Camadas(vis))
		{
			if (s.HasMeta(MetaSemRubro)) continue;
			foreach (string u in (string[])["aura", "contorno", "flash"])
				if (Uniform(s, u) > 0.001f) sujo.Add($"{u} {Uniform(s, u):0.###} na ordem {s.GetMeta("ordem", -1).AsInt32()}");
		}
		if (vis.FeridaNoMaterialDeTeste() is { } f && (f.Hema.Any(x => x > 0.001f) || f.Sang.Any(x => x > 0.001f)
														  || f.AmpBraco != Vector2.Zero || f.AmpPerna != Vector2.Zero))
			sujo.Add("ferida no corpo");
		return string.Join(", ", sujo);
	}

	/// <summary>A aura do Kaio-ken desta: o bit no no `Aura`, ele a vista, e o desenho dele com a folha do Kaio-ken a vista.</summary>
	private static bool AuraDoKaiokenAVista(Node2D corpo) =>
		corpo.GetNodeOrNull<Aura>("Aura") is { } aura && aura.NoKaioken && aura.IsVisibleInTree()
		&& aura.DesenhoDeTeste.IsVisibleInTree() && aura.DesenhoDeTeste.SimboloDeTeste == Jandirus.Core.Forms.FolhaDeAura.Kaioken;

	private static string DescreverAAura(Node2D corpo) =>
		corpo.GetNodeOrNull<Aura>("Aura") is { } aura
			? $"NoKaioken {aura.NoKaioken}, no a vista {aura.IsVisibleInTree()}, desenho a vista {aura.DesenhoDeTeste.IsVisibleInTree()} "
			  + $"com o simbolo {aura.DesenhoDeTeste.SimboloDeTeste?.ToString() ?? "nenhum"}"
			: "o corpo nao tem o no `Aura`";

	// =====================================================================
	// A FOTO DO CORPO NO MUNDO
	// =====================================================================
	/// <summary>Uma foto da tela em RGBA8, em bytes (a comparacao pixel a pixel e por eles: um `GetPixel` por pixel da tela custa demais).</summary>
	private sealed record Foto(int W, int H, byte[] D);

	/// <summary>
	/// A FOTO DE MEDIDA DE UM CORPO: a tela COM o boneco e SEM ele (o no `Visual` escondido), com o que tapa o corpo escondido e o HUD fora;
	/// a luz do dia daquele instante; e a POSE das camadas do personagem na foto com ele (a animacao, o quadro, o lado e o lugar na tela).
	/// </summary>
	private sealed record FotoDoCorpo(Foto Com, Foto Sem, Color Luz, string Pose);

	/// <summary>As duas fotos de ANTES, na MESMA pose: a segunda diz quais pixels mudam sozinhos (ficam fora da mascara).</summary>
	private async Tarefas.Task<(FotoDoCorpo? A, FotoDoCorpo? B)> DuasFotosDeAntes(GameServer srv, int id, Node2D corpo, CharacterVisual vis, string fase)
	{
		bool limpo = await SemFeridas(srv, id, vis);
		string sujeira = SujeiraNoCorpo(vis);
		if (!Montagem($"{fase} antes da foto o corpo esta inteiro e sem contorno, impacto ou lampejo", limpo && sujeira.Length == 0, sujeira)) return (null, null);
		FotoDoCorpo? a = await FotografarCorpo(corpo, vis, null, 6);
		FotoDoCorpo? b = a != null ? await FotografarCorpo(corpo, vis, a.Pose, 8) : null;
		Montagem($"{fase} as duas fotos de antes sairam, na mesma pose, com a luz do dia lida", a != null && b != null,
				 a == null ? "sem a primeira (headless nao renderiza, ou sem o `CanvasModulate` da `Iluminacao`)"
				 : b == null ? "a segunda nao achou a pose da primeira em 8 s" : $"pose [{a.Pose}]");
		return (a, b);
	}

	/// <summary>
	/// A foto de DURANTE (ou de depois), na pose da foto de antes, com o corpo inteiro e limpo. ESPERA O BALAO DO GRITO SUMIR ("KAIOKEN!!",
	/// 2,7 s pela conta do `BalaoDeFala`): ele desenha por cima do corpo (z 21) e e do corpo, e a foto sem o boneco nao o tira. E confere
	/// que o Kaio-ken continua como estava (`aceso`) depois da foto: o tique de 1 s do servidor pode derruba-lo no meio. E que, DEPOIS da
	/// foto, o corpo continua sem ferida, contorno, impacto ou lampejo: o mesmo tique fere, e a busca da pose dura ate 8 s.
	/// </summary>
	private async Tarefas.Task<FotoDoCorpo?> FotoDeDurante(GameServer srv, int id, Node2D corpo, CharacterVisual vis, string pose, bool aceso, string fase)
	{
		bool calado = await Ate(() => corpo.GetNodeOrNull<CanvasItem>("Balao") is not { Visible: true }, 8);
		bool limpo = await SemFeridas(srv, id, vis);
		string sujeira = SujeiraNoCorpo(vis);
		if (!Montagem($"{fase} antes da foto o balao sumiu e o corpo esta inteiro e sem contorno, impacto ou lampejo",
					  calado && limpo && sujeira.Length == 0, $"balao sumiu {calado}, inteiro {limpo}; {sujeira}"))
			return null;
		FotoDoCorpo? d = await FotografarCorpo(corpo, vis, pose, 8);
		if (!Montagem($"{fase} a foto saiu na pose da foto de antes", d != null, $"pose de antes [{pose}], agora [{Pose(vis)}]")) return null;
		bool igual = srv.PalcoV30_Kaioken(id).Aceso == aceso && LerORubro(vis, aceso).TodasCertas;
		// E O CORPO CONTINUOU LIMPO: a busca da pose pode durar 8 s, e o tique do Kaio-ken fere no meio (a ferida pinta por cima do rubro)
		string sujeiraDepois = SujeiraNoCorpo(vis);
		return Montagem($"{fase} o Kaio-ken continuou {(aceso ? "aceso" : "apagado")} e o corpo sem sujeira ate o fim da foto",
						igual && sujeiraDepois.Length == 0,
						$"servidor {srv.PalcoV30_Kaioken(id)}; {LerORubro(vis, aceso)}; sujeira depois da foto [{sujeiraDepois}]")
			? d : null;
	}

	/// <summary>O Kaio-ken cobra vida (o `SpreadDamage` do tique), e a ferida e pintura por cima do rubro: o corpo volta inteiro antes da foto.</summary>
	private async Tarefas.Task<bool> SemFeridas(GameServer srv, int id, CharacterVisual vis)
	{
		srv.InteiroNaFoto(id);
		return await Ate(() => vis.FeridaNoMaterialDeTeste() is not { } f
									|| (f.Hema.All(x => x <= 0.001f) && f.Sang.All(x => x <= 0.001f) && f.AmpBraco == Vector2.Zero
										&& f.AmpPerna == Vector2.Zero), 3);
	}

	private async Tarefas.Task<FotoDoCorpo?> FotografarCorpo(Node2D corpo, CharacterVisual vis, string? pose, double prazo)
	{
		var escondidos = new List<CanvasItem>();
		var apagadas = new List<(CanvasItem No, Color Antes)>();
		Hud? hud = Hud.Instancia;
		bool hudAntes = hud?.Visible ?? false;
		try
		{
			foreach (string nome in NosQueTapamOCorpo)
				if (corpo.GetNodeOrNull<CanvasItem>(nome) is { Visible: true } n) { n.Visible = false; escondidos.Add(n); }
			// AS COLADAS SOMEM PELO ALFA, e nao pelo `Visible`: o `Aplicar` do boneco e o dono da visibilidade das camadas e a devolve na
			// troca de pose. Elas tem relogio proprio e brilham POR CIMA do corpo -- na foto de medida seriam um pixel que anda sozinho.
			foreach (AnimatedSprite2D s in Camadas(vis))
				if (s.HasMeta(MetaSemRubro)) { apagadas.Add((s, s.SelfModulate)); s.SelfModulate = new Color(1, 1, 1, 0); }
			if (hud != null) hud.Visible = false;
			await Desenhados(3);

			Foto? com = null;
			string achada = "";
			double fim = Agora + prazo;
			while (Agora < fim && com == null)
			{
				string s1 = Pose(vis);
				await Quadros(1);
				Foto? f = Tela();
				string s2 = Pose(vis);
				if (f != null && s1 == s2 && (pose == null || s2 == pose)) { com = f; achada = s2; }
			}
			if (com == null || LuzDoDia() is not { } luz) return null;

			vis.Visible = false;
			Foto? sem;
			try
			{
				await Desenhados(3);
				await Quadros(1);
				sem = Tela();
			}
			finally { vis.Visible = true; }
			if (sem == null || sem.D.Length != com.D.Length || LuzDoDia() is not { } luz2 || !luz2.IsEqualApprox(luz)) return null;
			return new FotoDoCorpo(com, sem, luz, achada);
		}
		finally
		{
			foreach (CanvasItem n in escondidos) if (IsInstanceValid(n)) n.Visible = true;
			foreach ((CanvasItem n, Color c) in apagadas) if (IsInstanceValid(n)) n.SelfModulate = c;
			if (hud != null && IsInstanceValid(hud)) hud.Visible = hudAntes;
		}
	}

	/// <summary>A POSE NA FOTO: animacao, quadro, lado, visibilidade e lugar na tela de cada camada do personagem.</summary>
	private static string Pose(CharacterVisual vis)
	{
		var sb = new System.Text.StringBuilder();
		foreach (AnimatedSprite2D s in Camadas(vis))
		{
			if (s.HasMeta(MetaSemRubro)) continue;
			Vector2 o = s.GetGlobalTransformWithCanvas().Origin;
			sb.Append(s.Visible ? '+' : '-').Append(s.Animation.ToString()).Append('#').Append(s.Frame).Append(s.FlipH ? 'e' : 'd')
			  .Append('@').Append(o.X.ToString("0.##")).Append(',').Append(o.Y.ToString("0.##")).Append(' ');
		}
		return sb.ToString();
	}

	/// <summary>A luz do dia na tela: a cor do `CanvasModulate` da `Iluminacao` (o `AmbienteDia` ao meio-dia), ou nulo sem ele.</summary>
	private static Color? LuzDoDia() => World.Instancia?.GetNodeOrNull<CanvasModulate>("Iluminacao/Ambiente")?.Color;

	// =====================================================================
	// A FOTO DO ROSTO
	// =====================================================================
	/// <summary>
	/// A tela com o rosto (ou sem ele), com o RISCO azul escondido (ele passa por cima do rosto, meio transparente: o pixel seria rosto e
	/// risco misturados). O rosto nao pode ter sido refeito no meio da foto.
	/// </summary>
	private async Tarefas.Task<Foto?> FotoDoRosto(PainelDeLuta p, bool comRosto)
	{
		Control? risco = p.GetNodeOrNull<Control>("Risco");
		bool riscoAntes = risco?.Visible ?? false;
		if (risco != null) risco.Visible = false;
		if (!comRosto) p.Rosto.Visible = false;
		try
		{
			await Desenhados(3);
			for (int tentativa = 0; tentativa < 10; tentativa++)
			{
				int r = p.Rosto.RefeitosDeTeste;
				await Quadros(1);
				Foto? f = Tela();
				if (f != null && r == p.Rosto.RefeitosDeTeste) return f;
			}
			return null;
		}
		finally
		{
			if (risco != null && IsInstanceValid(risco)) risco.Visible = riscoAntes;
			p.Rosto.Visible = true;
		}
	}

	// =====================================================================
	// AS CONTAS
	// =====================================================================
	/// <summary>O que a comparacao leu.</summary>
	/// <param name="Mascara">Pixels do corpo: a foto com ele difere da foto sem ele.</param>
	/// <param name="Instaveis">Desses, os que mudaram entre as duas fotos de antes (na mesma pose): fora da medida.</param>
	/// <param name="Tapados">Os que tem outra coisa na frente ou atras agora (a foto SEM o corpo mudou): fora da medida.</param>
	/// <param name="Medidos">Os que sobram, e a conta e conferida neles.</param>
	/// <param name="Fora">Os medidos fora da folga.</param>
	/// <param name="Mudou">Os medidos que mudaram em relacao a foto de antes (mais que a folga).</param>
	private readonly record struct Medida(int Mascara, int Instaveis, int Tapados, int Medidos, int Fora, int Mudou, Color MediaAntes,
										  Color MediaDurante, double PiorErro, string PiorPixel)
	{
		public override string ToString() =>
			$"mascara {Mascara} px ({Instaveis} instaveis, {Tapados} tapados), {Medidos} medidos: {Fora} fora da folga (pior erro "
			+ $"{PiorErro:0.0}/255{PiorPixel}), {Mudou} mudaram; cor media do corpo antes {Rgb(MediaAntes)}, depois {Rgb(MediaDurante)}";
	}

	/// <summary>A conta seguida no mundo: medida que diz alguma coisa, ate 1% fora (ver `ForaToleradaNoMundo`), e o corpo MUDOU.</summary>
	private static bool SegueAConta(Medida m) =>
		m.Medidos >= MinimoDeMedidos && m.Fora <= m.Medidos * ForaToleradaNoMundo && m.Mudou >= m.Medidos / 2
		&& m.Instaveis <= m.Mascara / 10 && m.Tapados <= m.Mascara / 10;

	/// <summary>A volta no mundo: nenhum pixel medido fora da foto de antes (sem rubro a pintura e a mesma, pixel a pixel, mesmo a do alfa no meio).</summary>
	private static bool VoltouAoDeAntes(Medida m) =>
		m.Medidos >= MinimoDeMedidos && m.Fora == 0 && m.Instaveis <= m.Mascara / 10 && m.Tapados <= m.Mascara / 10;

	private static bool RostoSegueAConta(Medida m) => m.Medidos >= MinimoDeMedidos && m.Fora == 0 && m.Mudou >= m.Medidos / 2 && m.Instaveis <= m.Mascara / 10;

	private static bool RostoVoltou(Medida m) => m.Medidos >= MinimoDeMedidos && m.Fora == 0 && m.Instaveis <= m.Mascara / 10;

	/// <summary>
	/// O CORPO NO MUNDO. A mascara sai das fotos de antes (`a` com e sem o boneco; `b` e a segunda com, na mesma pose); `d` e a de durante.
	/// Avermelhado, o esperado e `luz_d * Lavar(antes / luz_a)`; apagado, e a propria foto de antes.
	/// </summary>
	private static Medida CompararCorpo(FotoDoCorpo a, FotoDoCorpo b, FotoDoCorpo d, bool avermelhado, int folga)
	{
		byte[] ac = a.Com.D, asem = a.Sem.D, bc = b.Com.D, dc = d.Com.D, dsem = d.Sem.D;
		if (bc.Length != ac.Length || dc.Length != ac.Length || dsem.Length != ac.Length || asem.Length != ac.Length)
			return new Medida(0, 0, 0, 0, 0, 0, default, default, 0, " (as fotos tem tamanhos diferentes)");
		int mascara = 0, instaveis = 0, tapados = 0, medidos = 0, fora = 0, mudou = 0;
		double pior = 0, sa0 = 0, sa1 = 0, sa2 = 0, sd0 = 0, sd1 = 0, sd2 = 0;
		string piorPx = "";
		for (int i = 0; i + 3 < ac.Length; i += 4)
		{
			if (Dif(ac, asem, i) <= LimiarDoCorpo) continue;
			mascara++;
			if (Dif(ac, bc, i) > FolgaDeParado) { instaveis++; continue; }
			if (Dif(asem, dsem, i) > FolgaDeParado) { tapados++; continue; }
			medidos++;
			(double er, double eg, double eb) = avermelhado ? EsperadoNaLuz(ac[i], ac[i + 1], ac[i + 2], a.Luz, d.Luz) : (ac[i], ac[i + 1], ac[i + 2]);
			double erro = Math.Max(Math.Abs(dc[i] - er), Math.Max(Math.Abs(dc[i + 1] - eg), Math.Abs(dc[i + 2] - eb)));
			if (erro > folga) fora++;
			if (erro > pior)
			{
				pior = erro;
				int px = i / 4;
				piorPx = $" em ({px % a.Com.W},{px / a.Com.W}): antes ({ac[i]},{ac[i + 1]},{ac[i + 2]}), esperado ({er:0},{eg:0},{eb:0}), "
						 + $"na foto ({dc[i]},{dc[i + 1]},{dc[i + 2]})";
			}
			if (Dif(dc, ac, i) > folga) mudou++;
			sa0 += ac[i]; sa1 += ac[i + 1]; sa2 += ac[i + 2];
			sd0 += dc[i]; sd1 += dc[i + 1]; sd2 += dc[i + 2];
		}
		int n = Math.Max(medidos, 1);
		return new Medida(mascara, instaveis, tapados, medidos, fora, mudou, new Color((float)(sa0 / n / 255), (float)(sa1 / n / 255), (float)(sa2 / n / 255)),
						  new Color((float)(sd0 / n / 255), (float)(sd1 / n / 255), (float)(sd2 / n / 255)), pior, piorPx);
	}

	/// <summary>
	/// O ROSTO NO PAINEL, dentro da janela dele: a mascara sai de `a` (com o rosto) e `sem` (sem ele), com `b` (a segunda com) dizendo o que
	/// muda sozinho; o esperado e `Lavar(antes)` exato, sem luz (a camada do HUD nao a leva). Nao ha "tapado": o painel nao tem o mundo na frente.
	/// </summary>
	private static Medida CompararRosto(Foto a, Foto b, Foto sem, Foto d, Rect2I janela, bool avermelhado)
	{
		if (b.D.Length != a.D.Length || sem.D.Length != a.D.Length || d.D.Length != a.D.Length)
			return new Medida(0, 0, 0, 0, 0, 0, default, default, 0, " (as fotos tem tamanhos diferentes)");
		int mascara = 0, instaveis = 0, medidos = 0, fora = 0, mudou = 0;
		double pior = 0, sa0 = 0, sa1 = 0, sa2 = 0, sd0 = 0, sd1 = 0, sd2 = 0;
		string piorPx = "";
		Color semLuz = new(1, 1, 1);
		for (int y = Math.Max(janela.Position.Y, 0); y < Math.Min(janela.End.Y, a.H); y++)
			for (int x = Math.Max(janela.Position.X, 0); x < Math.Min(janela.End.X, a.W); x++)
			{
				int i = (y * a.W + x) * 4;
				if (Dif(a.D, sem.D, i) <= LimiarDoRosto) continue;
				mascara++;
				if (Dif(a.D, b.D, i) > FolgaDeParado) { instaveis++; continue; }
				medidos++;
				byte[] ac = a.D, dc = d.D;
				(double er, double eg, double eb) = avermelhado ? EsperadoNaLuz(ac[i], ac[i + 1], ac[i + 2], semLuz, semLuz) : (ac[i], ac[i + 1], ac[i + 2]);
				double erro = Math.Max(Math.Abs(dc[i] - er), Math.Max(Math.Abs(dc[i + 1] - eg), Math.Abs(dc[i + 2] - eb)));
				if (erro > FolgaDoRosto) fora++;
				if (erro > pior)
				{
					pior = erro;
					piorPx = $" em ({x},{y}): antes ({ac[i]},{ac[i + 1]},{ac[i + 2]}), esperado ({er:0},{eg:0},{eb:0}), na foto ({dc[i]},{dc[i + 1]},{dc[i + 2]})";
				}
				if (Dif(dc, ac, i) > FolgaDoRosto) mudou++;
				sa0 += ac[i]; sa1 += ac[i + 1]; sa2 += ac[i + 2];
				sd0 += dc[i]; sd1 += dc[i + 1]; sd2 += dc[i + 2];
			}
		int n = Math.Max(medidos, 1);
		return new Medida(mascara, instaveis, 0, medidos, fora, mudou, new Color((float)(sa0 / n / 255), (float)(sa1 / n / 255), (float)(sa2 / n / 255)),
						  new Color((float)(sd0 / n / 255), (float)(sd1 / n / 255), (float)(sd2 / n / 255)), pior, piorPx);
	}

	/// <summary>O pixel esperado (0-255) com o Kaio-ken aceso: o de antes sem a luz de antes, lavado, e com a luz de agora.</summary>
	private static (double R, double G, double B) EsperadoNaLuz(byte r, byte g, byte b, Color luzAntes, Color luzAgora)
	{
		double cr = Math.Clamp(r / 255.0 / luzAntes.R, 0, 1), cg = Math.Clamp(g / 255.0 / luzAntes.G, 0, 1), cb = Math.Clamp(b / 255.0 / luzAntes.B, 0, 1);
		(double lr, double lg, double lb) = Lavar(cr, cg, cb);
		return (lr * luzAgora.R * 255, lg * luzAgora.G * 255, lb * luzAgora.B * 255);
	}

	/// <summary>A CONTA DO RUBRO, escrita a mao (ver o cabecalho): a luminancia escolhe o tom, a forca diz quanto do desenho fica.</summary>
	private static (double R, double G, double B) Lavar(double r, double g, double b)
	{
		double luz = PesoR * r + PesoG * g + PesoB * b, k = luz * Ganho + Piso, forca = RubroEsperado.A;
		double ar = Math.Clamp(RubroEsperado.R * k, 0, 1), ag = Math.Clamp(RubroEsperado.G * k, 0, 1), ab = Math.Clamp(RubroEsperado.B * k, 0, 1);
		return (r * (1 - forca) + ar * forca, g * (1 - forca) + ag * forca, b * (1 - forca) + ab * forca);
	}

	/// <summary>A diferenca entre dois pixels no canal que mais mudou, em 1/255.</summary>
	private static int Dif(byte[] x, byte[] y, int i) =>
		Math.Max(Math.Abs(x[i] - y[i]), Math.Max(Math.Abs(x[i + 1] - y[i + 1]), Math.Abs(x[i + 2] - y[i + 2])));

	private static string Rgb(Color c) => $"({(int)Math.Round(c.R * 255)},{(int)Math.Round(c.G * 255)},{(int)Math.Round(c.B * 255)})";

	/// <summary>Um `Control` na tela (pixel da janela, ja com a escala).</summary>
	private static Rect2 NaTela(Control c)
	{
		Transform2D t = c.GetGlobalTransformWithCanvas();
		Vector2 a = t * Vector2.Zero, b = t * c.Size;
		return new Rect2(a, b - a);
	}

	/// <summary>Um retangulo da tela na foto, pelo fator foto/tela (o do `RoboDaBarra`), arredondado pra fora.</summary>
	private Rect2I NaFoto(Foto f, Rect2 tela)
	{
		Vector2 visivel = GetViewport().GetVisibleRect().Size;
		float kx = f.W / visivel.X, ky = f.H / visivel.Y;
		int x0 = Math.Clamp((int)Math.Floor(tela.Position.X * kx), 0, f.W), y0 = Math.Clamp((int)Math.Floor(tela.Position.Y * ky), 0, f.H);
		int x1 = Math.Clamp((int)Math.Ceiling(tela.End.X * kx), 0, f.W), y1 = Math.Clamp((int)Math.Ceiling(tela.End.Y * ky), 0, f.H);
		return new Rect2I(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
	}

	// =====================================================================
	// A TELA E AS FOTOS DO DONO
	// =====================================================================
	private Foto? Tela()
	{
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) return null;
		img.Convert(Image.Format.Rgba8);
		return new Foto(img.GetWidth(), img.GetHeight(), img.GetData());
	}

	/// <summary>
	/// A FOTO PRO DONO: a tela inteira, com TUDO aparecendo (a aura, o HUD, o rosto). Com `ampliarOPainel`, tambem o painel de status com
	/// 12 px de folga ampliado 3x (vizinho mais proximo: nao inventa cor), como as do `RoboDaBarra`.
	/// </summary>
	private async Tarefa FotoDoDono(string nome, bool ampliarOPainel = false)
	{
		await Desenhados(3);
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) { Nota($"sem a foto `dkaiored-{nome}` (headless nao renderiza)"); return; }
		img.Convert(Image.Format.Rgba8);
		string caminho = ProjectSettings.GlobalizePath($"user://dkaiored-{nome}.png");
		if (img.SavePng(caminho) != Error.Ok) { Nota($"a foto `{caminho}` nao gravou"); return; }
		_fotosGravadas.Add(nome);
		Nota($"foto pro dono: {caminho}");
		if (!ampliarOPainel || Hud.RetanguloDoStatus is not { } status) return;
		Rect2I recorte = NaFoto(new Foto(img.GetWidth(), img.GetHeight(), []), status.Grow(12));
		if (recorte.Size.X <= 0 || recorte.Size.Y <= 0) return;
		Image painel = img.GetRegion(recorte);
		painel.Resize(painel.GetWidth() * 3, painel.GetHeight() * 3, Image.Interpolation.Nearest);
		string ampliada = ProjectSettings.GlobalizePath($"user://dkaiored-{nome}-ampliado.png");
		if (painel.SavePng(ampliada) == Error.Ok) Nota($"foto pro dono: {ampliada}");
	}

	// =====================================================================
	// AS ESPERAS
	// =====================================================================
	private async Tarefa Quadros(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
	}

	/// <summary>
	/// Espera N quadros DESENHADOS (a tela pode pular desenho num quadro de processo), ate o prazo: com a janela minimizada o motor nao
	/// desenha e a espera sem prazo deixaria o robo sem veredito. A foto que sair velha ou preta cai nas montagens de pose e de mascara.
	/// </summary>
	private async Tarefa Desenhados(int n, double prazo = 5)
	{
		long alvo = Engine.GetFramesDrawn() + n;
		double fim = Agora + prazo;
		while (Engine.GetFramesDrawn() < alvo && Agora < fim) await Quadros(1);
	}

	private async Tarefa Segundos(double s)
	{
		double fim = Agora + s;
		while (Agora < fim) await Quadros(1);
	}

	private async Tarefas.Task<bool> Ate(Func<bool> cond, double segundos)
	{
		double fim = Agora + segundos;
		while (Agora < fim)
		{
			if (cond()) return true;
			await Quadros(1);
		}
		return cond();
	}
}
