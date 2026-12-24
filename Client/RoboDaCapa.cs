using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.World;
using Jandirus.Net;
using Jandirus.Server;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DA CAPA (`--diagcapa`, o pedido 289, 2026-12-05). O dono: *"capas ao sentar no chao balancam mt rapido, como se o fps da animacao
/// ficasse absurdamente alto, os jogadores acharam q seria legal manter esse fps alto na capa ao usar power up quando ja tem a aura liberada
/// (aura de carga com ki control) mas nao ao meditar, pq fica estranho , nocauteado isso acontece tb oq n deveria"*.
///
/// O OBSERVAVEL E TROCAS DE QUADRO POR SEGUNDO de uma camada, contadas num RELOGIO PROPRIO: o robo chama o `_Process` de producao do boneco
/// com um passo fixo de 0,005 s (bem menor que o quadro mais curto de qualquer folha, 0,1 s; e menor que os 0,0083 s de um quadro da capa
/// ao vento) por uma janela de 2,4 s, na mesma passada do motor -- a contagem e exata e nao depende do fps da maquina (o molde e o
/// `RoboDeForma.ODonoDoRelogio`). A previsao sai da FOLHA (quadros e delays do `.tres`), e nao da producao:
///   * no tempo DESENHADO: a folha inteira no ciclo dela (`Clothes_HoodedCloak` sentada, 12 quadros de 0,1 s = 10/s);
///   * no compasso do CORPO (o de hoje): a folha inteira no ciclo do corpo (sentado o corpo e 1 quadro de 0,1 s: a mesma capa, 120/s);
///   * AO VENTO: a folha inteira a cada 0,1 s (`Clothes_HoodedCloak` em pe, 8 quadros = 80/s).
/// Por grupos:
///   C1-C9.  O LABORATORIO: um boneco de verdade (o `Vestir` de producao) com a `Clothes_HoodedCloak`, a `FlowingCape`, a `ClothesSaiyanSuit`
///           (roupa que nao e capa) e o cabelo `Goku`, posto em cada pose pelo `SetPose`/`SetMotion` de producao e com a `CapaAoVento`
///           escrita a mao.
///   C10-C11. Os dois defeitos injetados (`CharacterVisual.CapaNoCompassoDoCorpoDeTeste`, `CapaSemVentoDeTeste`): as mesmas reguas reprovam.
///   C12-C14. (2026-12-06, a revisao) AS DUAS CERCAS em corpos que meditam ou caem em VARIOS quadros: no de ciclo longo (`Goron` 3,6 s; a
///           `female majin base (small)` caida, 2,8 s) a capa segue o corpo como antes, com a aura de carga inclusive; no de ciclo curto
///           (`Makyojin`, 2 quadros em 0,2 s) vale o tempo desenhado. E a C2 mudou de lado NO MESMO DIA: o dono disse "capas", entao o
///           cabelo e o traje sentados ficam no compasso do corpo, como antes do pedido (era "as outras camadas tambem").
///   W1-W7.  NO MUNDO (`--host`): o meu corpo e um corpo alheio forjado ao lado (`GameServer.CapaPalco.cs`), os dois de `Clothes_HoodedCloak`;
///           a tecla C pela porta de producao (a minha pelo `SendCarregar`, a dele pelo `Carregar`), e a `CapaAoVento` tem de chegar ao boneco
///           pelo caminho de jogo (o efeito `aura_carga` no meu, o bit `Carregando` do snapshot no dele -> `CargaVisual.Definir`).
///   C15-C23. (2026-12-06, o pedido 295 -- o dono: *"Sim, balancar"*) AS NOVE CAPAS SEM BALANCO DESENHADO EM PE (seis sem `default_*`, tres de
///           `default_*` de um quadro so): em pe com a aura de carga cada uma anda no lugar -- os 4 quadros do `walk_*` a cada 0,1 s, 40 trocas
///           por segundo; sem a aura, sentadas, caidas, voando, socando e treinando ficam como estavam; soltar o C devolve a parada; e o vento
///           que vira nao recomeca a piscada do corpo; e SO A CAPA anda no lugar (C22: o `Hair_Goku` do mesmo boneco, que tambem nao tem
///           parada desenhada, fica no quadro dele), e as duas capas de balanco desenhado continuam no `default_*` delas (C23). O defeito
///           injetado e o `CharacterVisual.CapaParadaAoVentoDeTeste` (o jogo de antes).
///   W8-W12. (o pedido 295) NO MUNDO: o corpo alheio troca o capuz pela `ClothesDaimaouCape` (parada de um quadro) e eu pela `Clothes_Cape` (sem
///           parada); o C de producao poe as duas andando no lugar, e solta-lo devolve cada uma ao quadro parado dela.
/// Regua declarada e nao medida sai FALHA ("SEM MEDIDA") no veredito, e nunca verde. O veredito e a ULTIMA linha.
///
/// AS FOTOS (so registro; `Trailer/bruto/pedido286/capa/`): 01 o corpo alheio sentado de capa (o ritmo desenhado), 02 eu carregando com a
/// aura de carga e a capa ao vento, 03 o corpo alheio carregando de pe. E as do pedido 295 (`Trailer/bruto/pedido295/capa/`): 04 o corpo
/// alheio de `ClothesDaimaouCape` carregando, 05 eu de `Clothes_Cape` carregando, e a prancha 06 -- uma capa por linha, o ANTES (o botao) e
/// os quatro quadros seguidos do vento.
///
///     Godot --path . --janela --resolution 1280x720 --host --rede 13241 --campoteste 8 --horateste 0.5 --semfauna --kiteste --diagcapa
///         --raca Human --conta bancada_dcapa_cn --nome Encapuzado
/// </summary>
public partial class RoboDaCapa : Node
{
	private const string P = "[dcapa] ";

	// ---- A CONTA ESPERADA, A MAO (2026-12-05, o pedido 289) ----
	private const string Capuz = "res://Assets/Sprites/Clothes/Clothes_HoodedCloak.tres";
	private const string Esvoacante = "res://Assets/Sprites/Clothes/FlowingCape.tres";
	private const string Traje = "res://Assets/Sprites/Clothes/ClothesSaiyanSuit.tres";
	private const string Cabelo = "res://Assets/Sprites/Hair/Hair_Goku.tres";

	/// <summary>O ciclo da capa ao vento que o dono pediu pra manter (o 0,1 s do quadro unico do corpo sentado) -- escrito aqui, a mao.</summary>
	private const double RitmoDoVento = 0.1;

	/// <summary>O passo do relogio do robo e a janela da contagem (2,4 s = dois ciclos do capuz sentado, doze da peruca sentada).</summary>
	private const double Passo = 0.005, Janela = 2.4;

	/// <summary>Quantas trocas a contagem pode errar da previsao: o comeco e o fim da janela caem no meio de um quadro.</summary>
	private const int Folga = 2;

	/// <summary>O corpo alheio nasce a 3 tiles a leste de mim (na tela, longe o bastante pra foto mostrar os dois).</summary>
	private const float TilesDoOutro = 3;

	/// <summary>AS REGUAS, todas declaradas aqui: a que nao rodar (a fase dela foi cortada por uma montagem que reprovou) sai FALHA no veredito.</summary>
	private static readonly (string Id, string Nome)[] Reguas =
	[
		("C1", "SENTADO, A CAPA NO TEMPO DESENHADO: a `Clothes_HoodedCloak` em `meditate` (12 quadros de 0,1 s) troca 10 por segundo, e nao 120"),
		("C2", "SENTADO, SO A CAPA MUDA: o `Hair_Goku` e a `ClothesSaiyanSuit` (2 quadros cada) ficam no compasso do corpo, 20/s, como antes do pedido"),
		("C3", "CAIDO, A CAPA NO TEMPO DESENHADO: a `FlowingCape` em `ko` (7 quadros de 0,1 s) troca 10 por segundo, e nao 70"),
		("C4", "SENTADO COM A AURA DE CARGA NAO VENTA: a `Clothes_HoodedCloak` continua no tempo desenhado (10/s)"),
		("C5", "CAIDO COM A AURA DE CARGA NAO VENTA: a `FlowingCape` continua no tempo desenhado (10/s)"),
		("C6", "EM PE COM A AURA DE CARGA A CAPA VENTA: a folha inteira a cada 0,1 s (`Clothes_HoodedCloak` 80/s, `FlowingCape` 70/s)"),
		("C7", "EM PE SEM A AURA NADA MUDA: parado, as capas no compasso do corpo (3,3 s); andando, a `FlowingCape` no da caminhada"),
		("C8", "SO A CAPA VENTA: em pe com a aura de carga a `ClothesSaiyanSuit` fica no compasso do corpo parado (8 quadros por 3,3 s)"),
		("C9", "O SOCO FICA COMO HOJE: em `attack` a `FlowingCape` segue o relogio do corpo (os 7 quadros a cada 0,1 s do corpo)"),
		("C10", "(defeito injetado: a capa espremida no quadro unico do corpo) a mesma regua de C1 e C3 REPROVA"),
		("C11", "(defeito injetado: a aura de carga nao venta a capa) a mesma regua de C6 REPROVA"),
		("C12", "CORPO DE CICLO LONGO, A CAPA SEGUE O CORPO: o capuz sentado no `Goron` (3,6 s), a `FlowingCape` caida na `female majin base (small)` (2,8 s)"),
		("C13", "CORPO QUE MEDITA EM DOIS QUADROS CURTOS: no `Makyojin` (0,2 s) a `Clothes_HoodedCloak` sentada no tempo desenhado (10/s), e nao 60"),
		("C14", "CORPO DE CICLO LONGO SENTADO COM A AURA DE CARGA NAO VENTA: no `Goron` a `Clothes_HoodedCloak` segue o corpo (3,6 s)"),
		("C15", "(o pedido 295) AS NOVE CAPAS SEM BALANCO DESENHADO, EM PE COM A AURA DE CARGA, ANDAM NO LUGAR: os 4 quadros do `walk_east` a 40/s"),
		("C16", "AS NOVE EM PE SEM A AURA FICAM PARADAS COMO ANTES: as seis no quadro 0 do `walk_east` emprestado, as tres no `default_east`"),
		("C17", "AS NOVE SENTADAS E CAIDAS COM A AURA DE CARGA FICAM COMO SEM ELA: a mesma animacao (`meditate`, `ko`) e a mesma contagem"),
		("C18", "AS NOVE VOANDO, SOCANDO E TREINANDO COM A AURA DE CARGA FICAM NA MESMA ANIMACAO DE SEM ELA (nao vao pro `walk_east`)"),
		("C19", "AS NOVE SOLTAM O C E VOLTAM AO QUADRO PARADO (0 trocas, quadro 0) -- e apertando de novo andam no lugar de novo"),
		("C20", "(defeito injetado: as capas paradas com a aura, o jogo de antes do pedido 295) a mesma regua de C15 REPROVA nas nove"),
		("C21", "O VENTO QUE VIRA NAO RECOMECA A PISCADA DO CORPO: no 2o quadro do `default_east` (0,15 s) ele continua nele ao ligar e ao desligar"),
		("C22", "SO A CAPA ANDA NO LUGAR: no boneco das nove, o `Hair_Goku` (sem `default_east`, `walk_east` de 4 quadros) fica parado com a aura"
				+ " -- tambem quando o boneco inteiro escolhe a animacao de novo com o vento ja aceso (quem vira segurando o C)"),
		("C23", "AS DUAS CAPAS DE BALANCO DESENHADO NAO MUDAM: com a aura a `Clothes_HoodedCloak` e a `FlowingCape` ventam no `default_east` delas"),
		("C24", "RABO440.1 cauda comum acima das roupas e abaixo das capas mesmo trocando, perdendo e recuperando"),
		("C25", "RABO440.2 a roupa nao encobre a cauda, a capa cobre nos pixels em comum"),
		("C26", "RABO440.3 sem cauda vale a ordem original, no SSJ4 a cauda vermelha usa a pilha comum"),
		("C27", "CH442.1 dos cinco chapeus, so o verde esconde o cabelo no personagem e no retrato"),
		("C28", "CH442.2 os dezoito trajes de cabeca fechada ocultam o cabelo ate sair"),
		("C29", "CH442.3 bone, turbante, bandana e capa sem capuz ficam sob o cabelo"),
		("C30", "CH442.4 foto das quatro direcoes com e sem cobertura"),
		("C31", "RABO475.1 luz e sombra da cauda em cada forma e ao regenerar"),
		("C32", "G480. As capas e o molde do corpo partilham poses e tempos por idade"),
		("C33", "G480. A cauda de cada idade usa a paleta certa ao transformar e regenerar"),
		("W1", "NO MUNDO, O MEU CORPO: o C com Ki Control acende a aura no servidor, a `CapaAoVento` no meu boneco e a capa venta"),
		("W2", "NO MUNDO, EU SOLTO O C: a `CapaAoVento` apaga e a capa volta ao compasso do corpo parado"),
		("W3", "NO MUNDO, O CORPO ALHEIO DE PE: o bit `Carregando` do snapshot acende a `CapaAoVento` dele e a capa venta"),
		("W4", "NO MUNDO, O CORPO ALHEIO SENTADO COM A AURA: a capa no tempo desenhado (10/s), sem vento"),
		("W5", "NO MUNDO, O CORPO ALHEIO SENTADO SEM A AURA: a capa no tempo desenhado (10/s), e nao 120"),
		("W6", "NO MUNDO, O CORPO ALHEIO SOLTA O C: a `CapaAoVento` dele apaga e a capa volta ao compasso do corpo parado"),
		("W7", "(defeito injetado: a aura de carga nao venta a capa) a mesma regua de W3 REPROVA no corpo alheio"),
		("W8", "(o pedido 295) NO MUNDO, O CORPO ALHEIO DE `ClothesDaimaouCape`: o bit `Carregando` poe a capa andando no lugar (4 quadros, 40/s)"),
		("W9", "NO MUNDO, O CORPO ALHEIO SOLTA O C: a `ClothesDaimaouCape` volta ao `default_*` de um quadro, parada"),
		("W10", "NO MUNDO, O MEU CORPO DE `Clothes_Cape`: o C com Ki Control poe a capa andando no lugar (4 quadros, 40/s)"),
		("W11", "NO MUNDO, EU SOLTO O C: a `Clothes_Cape` volta ao quadro 0 do `walk_*` emprestado, parada"),
		("W12", "(defeito injetado: as capas paradas com a aura) a mesma regua de W8 REPROVA no corpo alheio que aperta o C de novo"),
	];

	private static readonly string[] FotosDoDono = ["01_capa_sentada_no_ritmo_desenhado", "02_capa_ao_vento_na_aura_de_carga", "03_capa_alheia_ao_vento"];

	/// <summary>(2026-12-06, o pedido 295) As duas fotos do mundo e a prancha das nove, e a pasta delas.</summary>
	private static readonly string[] FotosDasNove = ["04_capa_alheia_sem_balanco_ao_vento", "05_minha_capa_sem_balanco_ao_vento", "06_prancha_nove_capas"];
	private const string PastaDasNove = "res://Trailer/bruto/pedido295/capa";

	private int _ok, _falhou, _eu, _outro;
	private bool _carregando;
	private readonly HashSet<string> _medidas = [];
	private readonly HashSet<string> _fotosGravadas = [];
	private VisualCatalog? _cat;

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

	/// <summary>Os botoes de defeito nunca ficam ligados depois do robo, nem se ele cair no meio.</summary>
	public override void _ExitTree() => DesligarOsBotoes();

	private static void DesligarOsBotoes()
	{
		CharacterVisual.CapaNoCompassoDoCorpoDeTeste = false;
		CharacterVisual.CapaSemVentoDeTeste = false;
		CharacterVisual.CapaParadaAoVentoDeTeste = false;
		CharacterVisual.SocoTocaUmaVezDeTeste = true;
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

	/// <summary>DEVOLVE TUDO: os botoes, o C solto, o corpo forjado fora e a minha roupa de antes.</summary>
	private void Desmontar()
	{
		DesligarOsBotoes();
		if (_carregando) C?.SendCarregar(false);
		_carregando = false;
		S?.PalcoCapa_Limpar();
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
		GD.Print($"{P}===== A CAPA SENTADA, CAIDA E AO VENTO DA AURA DE CARGA (o pedido 289) =====");
		await Quadros(2);   // o `Boot` acaba o `_Ready` dele (o robo nasce la dentro, antes do mundo)

		const string dados = "res://Assets/Data/visual.json";
		_cat = Godot.FileAccess.FileExists(dados) ? VisualCatalog.Parse(Godot.FileAccess.GetFileAsString(dados)) : null;
		// O ciclo de 12 quadros de meditate e os sete de KO pertencem ao modelo antigo.
		// Manter as provas sobre as folhas originais e conferir as novas no mesmo processo.
		Geracoes480.OriginaisDaBancada = true;
		try
		{
			if (Montagem("o catalogo visual carrega e as tres pecas sao do guarda-roupa", _cat != null
						 && _cat.Roupas.Contains(Capuz) && _cat.Roupas.Contains(Esvoacante) && _cat.Roupas.Contains(Traje),
						 dados))
				OLaboratorio();

			await OMundo();
			if (_cat != null) await PaletaDaCauda475();
			if (_cat != null) await Chapeus442();
		}
		finally { Geracoes480.OriginaisDaBancada = false; }
		if (_cat != null) ConferirCapas480();
		if (_cat != null) await Cauda440();
		if (_cat != null) await PaletaDaCauda475(nova:true);
		if (_cat != null) await Chapeus442();
	}

	// =====================================================================
	// C1-C11 -- o laboratorio
	// =====================================================================
	/// <summary>Cada familia num boneco novo (nada sobra de uma pra outra), e os dois defeitos injetados no fim.</summary>
	private void OLaboratorio()
	{
		// O CORPO-BASE SENTA E CAI NUM QUADRO SO DE 0,1 s -- e a premissa do relato (sem ela o "antes" daria outro numero)
		CharacterVisual b0 = Boneco();
		b0.SetPose(Protocol.Pose.Meditando);
		double sentado = CicloDoCorpo(b0);
		b0.SetPose(Protocol.Pose.Nocauteado);
		double caido = CicloDoCorpo(b0);
		b0.QueueFree();
		Montagem("o corpo do boneco (`NewPaleMale`) medita e cai num quadro so de 0,1 s", Math.Abs(sentado - 0.1) < 1e-6 && Math.Abs(caido - 0.1) < 1e-6,
				 $"meditate {sentado:0.000} s, ko {caido:0.000} s");

		(bool c1, string d1) = Sentado(vento: false);
		Regua("C1", c1, d1);
		(bool c2, string d2) = SentadoOResto();
		Regua("C2", c2, d2);
		(bool c3, string d3) = Caido(vento: false);
		Regua("C3", c3, d3);
		(bool c4, string d4) = Sentado(vento: true);
		Regua("C4", c4, d4);
		(bool c5, string d5) = Caido(vento: true);
		Regua("C5", c5, d5);
		(bool c6, string d6) = EmPeAoVento();
		Regua("C6", c6, d6);
		(bool c7, string d7) = EmPeSemVento();
		Regua("C7", c7, d7);
		(bool c8, string d8) = SoACapaVenta();
		Regua("C8", c8, d8);
		(bool c9, string d9) = Socando();
		Regua("C9", c9, d9);
		(bool c12, string d12) = CorpoDeCicloLongo(vento: false);
		Regua("C12", c12, d12);
		(bool c13, string d13) = CorpoDeDoisQuadrosCurtos();
		Regua("C13", c13, d13);
		(bool c14, string d14) = CorpoDeCicloLongo(vento: true);
		Regua("C14", c14, d14);

		// ---- C10: com a capa espremida de novo, as duas reguas do relato reprovam (a C2 nao entra: cabelo e traje ja estao no corpo) ----
		CharacterVisual.CapaNoCompassoDoCorpoDeTeste = true;
		try
		{
			(bool a, string da) = Sentado(vento: false);
			(bool c, string dc) = Caido(vento: false);
			Regua("C10", !a && !c, $"C1 {(a ? "PASSOU" : "reprova")}: {da} || C3 {(c ? "PASSOU" : "reprova")}: {dc}");
		}
		finally { CharacterVisual.CapaNoCompassoDoCorpoDeTeste = false; }

		// ---- C11: sem o vento, a capa em pe com a aura fica no compasso do corpo e a C6 reprova ----
		CharacterVisual.CapaSemVentoDeTeste = true;
		try
		{
			(bool a, string da) = EmPeAoVento();
			Regua("C11", !a, $"C6 {(a ? "PASSOU" : "reprova")}: {da}");
		}
		finally { CharacterVisual.CapaSemVentoDeTeste = false; }

		AsNoveNoLaboratorio();   // (2026-12-06, o pedido 295) C15-C23
	}

	/// <summary>
	/// Um boneco de verdade, fora da tela, vestido pelo `Vestir` de producao: as duas capas, o traje e o cabelo `Goku`, virado pro leste. O
	/// corpo e o da raca, do genero e do indice pedidos (`VisualCatalog.CorpoSprite`); sem dizer nada, o `NewPaleMale` do Saiyajin.
	/// </summary>
	private CharacterVisual Boneco(string raca = "Saiyan", string genero = "Male", int corpo = 0)
	{
		var b = new CharacterVisual { Name = "BonecoDaCapa", Position = new Vector2(-5000, -5000) };
		AddChild(b);
		b.Vestir(_cat!, new Appearance { Corpo = corpo, Cabelo = "Goku",
										  Roupa = [new PecaDeRoupa(Capuz), new PecaDeRoupa(Esvoacante), new PecaDeRoupa(Traje)] }, raca, genero);
		b.SetMotion(Facing.East, false);
		return b;
	}

	/// <summary>A folha que o corpo deste boneco veste (a meta `src` do `Trocar`), so o nome do arquivo.</summary>
	private static string FolhaDoCorpo(CharacterVisual v) =>
		v.CamadasDeTeste().FirstOrDefault(c => c.Nome == "corpo").Sprite is { } s ? s.GetMeta("src", "").AsString().GetFile() : "";

	/// <summary>C1 e C4: sentado, com ou sem a aura de carga -- o capuz no tempo desenhado nos dois.</summary>
	private (bool, string) Sentado(bool vento)
	{
		CharacterVisual b = Boneco();
		try
		{
			b.SetPose(Protocol.Pose.Meditando);
			b.CapaAoVento = vento;
			Dictionary<string, Medida> m = Medir(b, Capuz);
			return Conferir(m, Capuz, Ritmo.Desenhado);
		}
		finally { b.QueueFree(); }
	}

	/// <summary>C2: sentado, sem a aura -- a peruca e o traje (que nao sao capa) ficam no compasso do corpo, como antes do pedido.</summary>
	private (bool, string) SentadoOResto()
	{
		CharacterVisual b = Boneco();
		try
		{
			b.SetPose(Protocol.Pose.Meditando);
			// (2026-12-18, o pedido 442) Medir o traje original com o capuz e, sem ele, o traje de novo e o cabelo visivel.
			(bool tampado, string detalhe) = Conferir(Medir(b, Traje), Traje, Ritmo.NoCorpo);
			b.Vestir(_cat!, new Appearance { Corpo = 0, Cabelo = "Goku",
				Roupa = [new PecaDeRoupa(Esvoacante), new PecaDeRoupa(Traje)] }, "Saiyan", "Male");
			b.SetPose(Protocol.Pose.Meditando);
			Dictionary<string, Medida> m = Medir(b, Cabelo, Traje);
			(bool a, string da) = Conferir(m, Cabelo, Ritmo.NoCorpo);
			(bool t, string dt) = Conferir(m, Traje, Ritmo.NoCorpo);
			return (tampado && a && t, $"{detalhe}; {da}; {dt}");
		}
		finally { b.QueueFree(); }
	}

	// ---- OS CORPOS QUE MEDITAM OU CAEM EM VARIOS QUADROS (2026-12-06, a revisao): a raca, o genero e o indice no `visual.json`, e o ciclo ----
	private const string RacaDoGoron = "Alien", RacaDaMajin = "Majin", RacaDoMakyo = "Makyo";
	private const int IndiceDoGoron = 8, IndiceDaMajinPequena = 1, IndiceDoMakyojin = 0;
	private const double CicloDoGoronSentado = 3.6, CicloDaMajinCaida = 2.8, CicloDoMakyojinSentado = 0.2;

	/// <summary>
	/// C12 e C14: num corpo de ciclo LONGO a capa segue o corpo, como antes do pedido -- sentada no `Goron` (4 quadros, 3,6 s) o capuz, sem a
	/// aura e com ela; caida na `female majin base (small)` (18 quadros, 2,8 s) a esvoacante (so sem a aura: a C14 e a do sentado).
	/// </summary>
	private (bool, string) CorpoDeCicloLongo(bool vento)
	{
		CharacterVisual g = Boneco(RacaDoGoron, "Male", IndiceDoGoron);
		CharacterVisual m = Boneco(RacaDaMajin, "Female", IndiceDaMajinPequena);
		try
		{
			g.SetPose(Protocol.Pose.Meditando);
			g.CapaAoVento = vento;
			m.SetPose(Protocol.Pose.Nocauteado);
			bool palco = FolhaDoCorpo(g) == "Goron.tres" && Math.Abs(CicloDoCorpo(g) - CicloDoGoronSentado) < 1e-6
						 && FolhaDoCorpo(m) == "female majin base (small).tres" && Math.Abs(CicloDoCorpo(m) - CicloDaMajinCaida) < 1e-6;
			(bool a, string da) = Conferir(Medir(g, Capuz), Capuz, Ritmo.NoCorpo);
			(bool e, string de) = vento ? (true, "(a caida fica na C12)") : Conferir(Medir(m, Esvoacante), Esvoacante, Ritmo.NoCorpo);
			return (palco && a && e, $"palco {palco} (`{FolhaDoCorpo(g)}` sentado {CicloDoCorpo(g):0.000} s, `{FolhaDoCorpo(m)}` caida "
									 + $"{CicloDoCorpo(m):0.000} s): {da}; {de}");
		}
		finally
		{
			g.QueueFree();
			m.QueueFree();
		}
	}

	/// <summary>C13: num corpo que medita em dois quadros curtos (`Makyojin`, 0,2 s) o capuz sentado fica no tempo desenhado, e nao a 60/s.</summary>
	private (bool, string) CorpoDeDoisQuadrosCurtos()
	{
		CharacterVisual b = Boneco(RacaDoMakyo, "Male", IndiceDoMakyojin);
		try
		{
			b.SetPose(Protocol.Pose.Meditando);
			bool palco = FolhaDoCorpo(b) == "Makyojin.tres" && Math.Abs(CicloDoCorpo(b) - CicloDoMakyojinSentado) < 1e-6;
			(bool a, string da) = Conferir(Medir(b, Capuz), Capuz, Ritmo.Desenhado);
			return (palco && a, $"palco {palco} (`{FolhaDoCorpo(b)}` sentado {CicloDoCorpo(b):0.000} s): {da}");
		}
		finally { b.QueueFree(); }
	}

	/// <summary>C3 e C5: caido, com ou sem a aura de carga -- a `FlowingCape` no tempo desenhado nos dois.</summary>
	private (bool, string) Caido(bool vento)
	{
		CharacterVisual b = Boneco();
		try
		{
			b.SetPose(Protocol.Pose.Nocauteado);
			b.CapaAoVento = vento;
			Dictionary<string, Medida> m = Medir(b, Esvoacante);
			return Conferir(m, Esvoacante, Ritmo.Desenhado);
		}
		finally { b.QueueFree(); }
	}

	/// <summary>C6: de pe, parado, com a aura de carga -- as duas capas ao vento.</summary>
	private (bool, string) EmPeAoVento()
	{
		CharacterVisual b = Boneco();
		try
		{
			b.SetPose(Protocol.Pose.Normal);
			b.CapaAoVento = true;
			Dictionary<string, Medida> m = Medir(b, Capuz, Esvoacante);
			(bool a, string da) = Conferir(m, Capuz, Ritmo.AoVento);
			(bool e, string de) = Conferir(m, Esvoacante, Ritmo.AoVento);
			return (a && e, $"{da}; {de}");
		}
		finally { b.QueueFree(); }
	}

	/// <summary>C7: de pe sem a aura -- parado, as duas capas no compasso do corpo (o numero de hoje); andando, a esvoacante no da caminhada.</summary>
	private (bool, string) EmPeSemVento()
	{
		CharacterVisual b = Boneco();
		try
		{
			b.SetPose(Protocol.Pose.Normal);
			Dictionary<string, Medida> parado = Medir(b, Capuz, Esvoacante);
			(bool a, string da) = Conferir(parado, Capuz, Ritmo.NoCorpo);
			(bool e, string de) = Conferir(parado, Esvoacante, Ritmo.NoCorpo);
			b.SetMotion(Facing.East, true);
			Dictionary<string, Medida> andando = Medir(b, Esvoacante);
			(bool w, string dw) = Conferir(andando, Esvoacante, Ritmo.NoCorpo);
			return (a && e && w, $"parado: {da}; {de} || andando: {dw}");
		}
		finally { b.QueueFree(); }
	}

	/// <summary>C8: de pe com a aura de carga, o traje (que nao e capa) fica no compasso do corpo.</summary>
	private (bool, string) SoACapaVenta()
	{
		CharacterVisual b = Boneco();
		try
		{
			b.SetPose(Protocol.Pose.Normal);
			b.CapaAoVento = true;
			Dictionary<string, Medida> m = Medir(b, Traje);
			return Conferir(m, Traje, Ritmo.NoCorpo);
		}
		finally { b.QueueFree(); }
	}

	/// <summary>
	/// C9: o SOCO, em laco pela janela inteira (o botao da `--diagflick` segura a pose, como a `RoboDeForma` faz no ATACANDO) -- a
	/// esvoacante no relogio do corpo, como hoje.
	/// </summary>
	private (bool, string) Socando()
	{
		CharacterVisual b = Boneco();
		CharacterVisual.SocoTocaUmaVezDeTeste = false;
		try
		{
			b.SetPose(Protocol.Pose.Atacando);
			Dictionary<string, Medida> m = Medir(b, Esvoacante);
			return Conferir(m, Esvoacante, Ritmo.NoCorpo);
		}
		finally
		{
			CharacterVisual.SocoTocaUmaVezDeTeste = true;
			b.QueueFree();
		}
	}

	// =====================================================================
	// C15-C23 -- as nove capas sem balanco desenhado em pe (o pedido 295)
	// =====================================================================
	private const string PastaDasCapas = "res://Assets/Sprites/Clothes/";

	/// <summary>AS SEIS SEM `default_*` (em pe emprestam o `walk_*`) -- medido nos `.tres` em 2026-12-06; as onze capas tem `walk_*` de 4 quadros.</summary>
	private static readonly string[] CapasSemParada =
		[.. new[] { "Clothes_Cape", "ClothesCape2", "Clothes_Cape2", "Clothes_KingVegetaCape", "ItemPiccoloCape", "Side Cape" }
			.Select(n => $"{PastaDasCapas}{n}.tres")];

	/// <summary>AS TRES DE `default_*` DE UM QUADRO SO.</summary>
	private static readonly string[] CapasDeUmQuadro =
		[.. new[] { "ClothesDaimaouCape", "Clothes_HoodlessCloak", "Clothes_Hooded Cloak 2" }.Select(n => $"{PastaDasCapas}{n}.tres")];

	private static readonly string[] AsNove = [.. CapasSemParada, .. CapasDeUmQuadro];

	private static string Curto(string folha) => folha.GetFile().GetBaseName();

	/// <summary>A parada de cada uma em pe sem o vento: o `walk_east` emprestado (as seis) ou o `default_east` de um quadro (as tres).</summary>
	private static string ParadaDe(string capa) => CapasSemParada.Contains(capa) ? "walk_east" : "default_east";

	/// <summary>Um boneco de verdade, fora da tela, vestido SO com esta capa (o `Vestir` de producao), virado pro leste e parado.</summary>
	private CharacterVisual BonecoDe(string capa)
	{
		var b = new CharacterVisual { Name = "BonecoDeUmaCapa", Position = new Vector2(-5000, -5000) };
		AddChild(b);
		b.Vestir(_cat!, new Appearance { Corpo = 0, Cabelo = "Goku", Roupa = [new PecaDeRoupa(capa)] }, "Saiyan", "Male");
		b.SetMotion(Facing.East, false);
		return b;
	}

	/// <summary>
	/// Uma das nove num boneco novo, na pose pedida, com ou sem a `CapaAoVento` -- escrita DEPOIS da pose, como no jogo (o C chega com o corpo
	/// ja parado): e o que a camada dela (ou a de <paramref name="folha"/>, outra peca do mesmo boneco) fez na janela. Nulo se ela nao esta la.
	/// </summary>
	private Medida? UmaDasNove(string capa, Protocol.Pose pose, bool vento, string? folha = null)
	{
		CharacterVisual b = BonecoDe(capa);
		try
		{
			b.SetPose(pose);
			b.CapaAoVento = vento;
			return Medir(b, folha ?? capa).TryGetValue(folha ?? capa, out Medida m) ? m : null;
		}
		finally { b.QueueFree(); }
	}

	/// <summary>
	/// (2026-12-06) O cabelo do boneco de uma das nove com o BONECO INTEIRO escolhendo a animacao de novo DEPOIS de a `CapaAoVento` ser escrita:
	/// ele vira pro sul e volta pro leste pelo `SetMotion` de producao, e cada virada passa TODAS as camadas pelo `Aplicar`. E a ordem de quem
	/// vira ou se transforma segurando o C; na da <see cref="UmaDasNove"/> (a pose antes do vento) so as capas escolhem de novo, e o cabelo
	/// nem chega na regra do "so a capa" (a contraprova que a tirava passou verde no ciclo `aw2`).
	/// </summary>
	private Medida? CabeloComOBonecoReaplicado(string capa, bool vento)
	{
		CharacterVisual b = BonecoDe(capa);
		try
		{
			b.SetPose(Protocol.Pose.Normal);
			b.CapaAoVento = vento;
			b.SetMotion(Facing.South, false);
			b.SetMotion(Facing.East, false);
			return Medir(b, Cabelo).TryGetValue(Cabelo, out Medida m) ? m : null;
		}
		finally { b.QueueFree(); }
	}

	private static string Relato(string capa, Medida? m) =>
		m is { } x ? $"`{Curto(capa)}` em `{x.Anim}` ({x.Quadros} q, sync {x.Sincronizada}): {x.Trocas} trocas = {x.Trocas / Janela:0.#}/s"
				   : $"`{Curto(capa)}` nao esta no boneco";

	/// <summary>A capa gira os 4 quadros do `walk_*` no ciclo do vento (96 trocas na janela, 40 por segundo)?</summary>
	private static bool AndaNoLugar(Medida? m, string anim) =>
		m is { Quadros: 4, Sincronizada: true } x && x.Anim.StartsWith(anim, StringComparison.Ordinal)
		&& Math.Abs(x.Trocas - x.Previsto(Ritmo.AoVento)) <= Folga;

	/// <summary>C15-C23: cada medida num boneco novo por capa (nada sobra de uma pra outra), e o defeito injetado no fim.</summary>
	private void AsNoveNoLaboratorio()
	{
		// A PREMISSA, lida nas folhas que os bonecos vestem: as nove tem `walk_east` de 4 quadros; as seis nao tem `default_east`, as tres o tem
		// de um quadro so (sem ela a conta de "40 por segundo" e a de "parada" dariam outro numero)
		var fora = new List<string>();
		foreach (string capa in AsNove)
		{
			CharacterVisual b = BonecoDe(capa);
			SpriteFrames? f = Camada(b, capa)?.SpriteFrames;
			int parada = f != null && f.HasAnimation("default_east") ? f.GetFrameCount("default_east") : 0;
			int andar = f != null && f.HasAnimation("walk_east") ? f.GetFrameCount("walk_east") : 0;
			if (!_cat!.Roupas.Contains(capa) || andar != 4 || parada != (CapasSemParada.Contains(capa) ? 0 : 1))
				fora.Add($"`{Curto(capa)}` (guarda-roupa {_cat.Roupas.Contains(capa)}, walk_east {andar} q, default_east {parada} q)");
			b.QueueFree();
		}
		if (!Montagem("(as nove) sao do guarda-roupa e tem `walk_east` de 4 quadros; seis sem `default_east`, tres com ele de um quadro so",
					  fora.Count == 0, fora.Count == 0 ? $"{AsNove.Length} capas" : string.Join("; ", fora)))
			return;
		// ...e o cabelo do boneco e como as seis: sem `default_east`, com `walk_east` de 4 quadros (sem isso a C22 nao mediria nada)
		CharacterVisual comCabelo = BonecoDe(AsNove[0]);
		SpriteFrames? doCabelo = Camada(comCabelo, Cabelo)?.SpriteFrames;
		bool cabeloSemParada = doCabelo != null && !doCabelo.HasAnimation("default_east") && doCabelo.HasAnimation("walk_east")
							   && doCabelo.GetFrameCount("walk_east") == 4;
		comCabelo.QueueFree();
		if (!Montagem("(o cabelo do boneco) o `Hair_Goku` nao tem `default_east` e tem `walk_east` de 4 quadros, como as seis capas sem parada",
					  cabeloSemParada))
			return;

		(List<string> naoAndam, string d15) = AsNoveAoVento();
		Regua("C15", naoAndam.Count == 0, d15);

		// ---- C16: sem a aura, a parada de antes ----
		var c16 = new List<string>();
		bool ok16 = true;
		foreach (string capa in AsNove)
		{
			Medida? m = UmaDasNove(capa, Protocol.Pose.Normal, vento: false);
			ok16 &= m is { Trocas: 0 } x && x.Anim == ParadaDe(capa);
			c16.Add(Relato(capa, m));
		}
		Regua("C16", ok16, string.Join("; ", c16));

		// ---- C17: sentada e caida, a aura nao muda nada (nem a animacao, nem a contagem) ----
		var c17 = new List<string>();
		bool ok17 = true;
		foreach (string capa in AsNove)
			foreach ((Protocol.Pose pose, string fam) in new[] { (Protocol.Pose.Meditando, "meditate"), (Protocol.Pose.Nocauteado, "ko") })
			{
				Medida? sem = UmaDasNove(capa, pose, vento: false), com = UmaDasNove(capa, pose, vento: true);
				bool ok = sem is { } a && com is { } c && a.Anim.StartsWith(fam, StringComparison.Ordinal) && c.Anim == a.Anim && c.Trocas == a.Trocas;
				ok17 &= ok;
				c17.Add($"{(ok ? "" : "REPROVA ")}{fam}: sem a aura {Relato(capa, sem)} | com {Relato(capa, com)}");
			}
		Regua("C17", ok17, string.Join("; ", c17));

		// ---- C18: voando, socando (o soco em laco, como na C9) e treinando, a aura nao muda a animacao ----
		var c18 = new List<string>();
		bool ok18 = true;
		CharacterVisual.SocoTocaUmaVezDeTeste = false;
		try
		{
			foreach (string capa in AsNove)
				foreach (Protocol.Pose pose in new[] { Protocol.Pose.Voando, Protocol.Pose.Atacando, Protocol.Pose.Treinando })
				{
					Medida? sem = UmaDasNove(capa, pose, vento: false), com = UmaDasNove(capa, pose, vento: true);
					bool ok = sem is { } a && com is { } c && c.Anim == a.Anim;
					ok18 &= ok;
					c18.Add($"{(ok ? "" : "REPROVA ")}`{Curto(capa)}` {pose}: sem a aura `{sem?.Anim}`, com `{com?.Anim}`");
				}
		}
		finally { CharacterVisual.SocoTocaUmaVezDeTeste = true; }
		Regua("C18", ok18, string.Join("; ", c18));

		// ---- C22: so a capa anda no lugar -- o cabelo do mesmo boneco, que tambem nao tem parada desenhada, fica como sem a aura ----
		// (2026-12-06) ...NAS DUAS ORDENS: com a pose antes do vento (a `UmaDasNove`: so as capas escolhem de novo) e com o boneco inteiro
		// escolhendo de novo depois de o vento acender (`CabeloComOBonecoReaplicado`). Na segunda o cabelo passa pelo `Aplicar` com o vento
		// aceso: sem o "so a capa" ele sairia "na pose" (`sync`) no `walk_east` e andaria no compasso do corpo -- a meta e as trocas dizem.
		var c22 = new List<string>();
		bool ok22 = true;
		foreach (string capa in AsNove)
		{
			Medida? sem = UmaDasNove(capa, Protocol.Pose.Normal, vento: false, folha: Cabelo);
			Medida? com = UmaDasNove(capa, Protocol.Pose.Normal, vento: true, folha: Cabelo);
			Medida? virou = CabeloComOBonecoReaplicado(capa, vento: true);
			bool ok = sem is { Trocas: 0 } a && com is { Trocas: 0 } c && c.Anim == a.Anim && c.Sincronizada == a.Sincronizada
					  && virou is { Trocas: 0 } v && v.Anim == a.Anim && v.Sincronizada == a.Sincronizada;
			ok22 &= ok;
			c22.Add($"{(ok ? "" : "REPROVA ")}com a `{Curto(capa)}`: sem a aura {Relato(Cabelo, sem)} | com {Relato(Cabelo, com)} | "
					+ $"com, e o boneco reaplicado {Relato(Cabelo, virou)}");
		}
		Regua("C22", ok22, string.Join("; ", c22));

		(bool ok19, string d19) = AsNoveSoltamOC();
		Regua("C19", ok19, d19);

		// ---- C20: com as capas paradas de novo, a C15 reprova em TODAS as nove ----
		CharacterVisual.CapaParadaAoVentoDeTeste = true;
		try
		{
			(List<string> reprovam, string d20) = AsNoveAoVento();
			Regua("C20", reprovam.Count == AsNove.Length, $"C15 reprova em {reprovam.Count} de {AsNove.Length}: {d20}");
		}
		finally { CharacterVisual.CapaParadaAoVentoDeTeste = false; }

		(bool ok21, string d21) = OVentoNaoRecomecaAPiscada();
		Regua("C21", ok21, d21);

		(bool ok23, string d23) = AsDuasDesenhadasAoVento();
		Regua("C23", ok23, d23);
	}

	/// <summary>
	/// C23: as duas capas que TEM balanco desenhado em pe continuam nele ao vento -- a regra das nove nao as pega. A C6 mede a contagem delas
	/// pelo numero de quadros da animacao que a camada esta tocando; aqui se confere QUAL animacao e (a `default_east` da folha, inteira).
	/// </summary>
	private (bool, string) AsDuasDesenhadasAoVento()
	{
		CharacterVisual b = Boneco();
		try
		{
			b.SetPose(Protocol.Pose.Normal);
			b.CapaAoVento = true;
			Dictionary<string, Medida> m = Medir(b, Capuz, Esvoacante);
			bool tudo = true;
			var linhas = new List<string>();
			foreach (string capa in new[] { Capuz, Esvoacante })
			{
				int desenhados = Camada(b, capa)?.SpriteFrames is { } f && f.HasAnimation("default_east") ? f.GetFrameCount("default_east") : 0;
				Medida? x = m.TryGetValue(capa, out Medida medida) ? medida : null;
				tudo &= desenhados > 1 && x is { Anim: "default_east", Sincronizada: true } y && y.Quadros == desenhados;
				linhas.Add($"{Relato(capa, x)} (a `default_east` da folha tem {desenhados} q)");
			}
			return (tudo, string.Join("; ", linhas));
		}
		finally { b.QueueFree(); }
	}

	/// <summary>C15 (e a C20, com o botao): em pe com a aura de carga, cada uma das nove anda no lugar. Devolve as que NAO andam, e o relato.</summary>
	private (List<string> NaoAndam, string Detalhe) AsNoveAoVento()
	{
		var naoAndam = new List<string>();
		var linhas = new List<string>();
		foreach (string capa in AsNove)
		{
			Medida? m = UmaDasNove(capa, Protocol.Pose.Normal, vento: true);
			if (!AndaNoLugar(m, "walk_east")) naoAndam.Add(Curto(capa));
			linhas.Add(Relato(capa, m));
		}
		return (naoAndam, $"quer `walk_east` a {4 / RitmoDoVento:0.#}/s | " + string.Join("; ", linhas));
	}

	/// <summary>C19: no MESMO boneco, a aura acende (anda no lugar), apaga (a parada de antes, no quadro 0) e acende de novo (anda de novo).</summary>
	private (bool, string) AsNoveSoltamOC()
	{
		bool tudo = true;
		var linhas = new List<string>();
		foreach (string capa in AsNove)
		{
			CharacterVisual b = BonecoDe(capa);
			try
			{
				b.SetPose(Protocol.Pose.Normal);
				b.CapaAoVento = true;
				Medida? ligado = Medir(b, capa).TryGetValue(capa, out Medida l) ? l : null;
				b.CapaAoVento = false;
				Medida? solto = Medir(b, capa).TryGetValue(capa, out Medida s) ? s : null;
				int quadro = Camada(b, capa)?.Frame ?? -1;
				b.CapaAoVento = true;
				Medida? deNovo = Medir(b, capa).TryGetValue(capa, out Medida d) ? d : null;
				bool ok = AndaNoLugar(ligado, "walk_east") && solto is { Trocas: 0 } x && x.Anim == ParadaDe(capa) && quadro == 0
						  && AndaNoLugar(deNovo, "walk_east");
				tudo &= ok;
				linhas.Add($"{(ok ? "" : "REPROVA ")}`{Curto(capa)}`: com a aura {ligado?.Trocas} trocas em `{ligado?.Anim}`, solto {solto?.Trocas} em "
						   + $"`{solto?.Anim}` (quadro {quadro}), de novo {deNovo?.Trocas} em `{deNovo?.Anim}`");
			}
			finally { b.QueueFree(); }
		}
		return (tudo, string.Join("; ", linhas));
	}

	/// <summary>
	/// C21: o corpo parado ha 0,15 s esta no 2o quadro da piscada (`default_east` do `NewPaleMale`: 0,1 s cada um dos tres primeiros). O
	/// vento que liga e que desliga nao pode devolve-lo ao primeiro: so as capas escolhem de novo, e o relogio do corpo nao e zerado.
	/// </summary>
	private (bool, string) OVentoNaoRecomecaAPiscada()
	{
		CharacterVisual b = BonecoDe(CapasDeUmQuadro[0]);
		try
		{
			b.SetPose(Protocol.Pose.Normal);
			AnimatedSprite2D? corpo = b.CamadasDeTeste().FirstOrDefault(c => c.Nome == "corpo").Sprite;
			for (int k = 0; k < 30; k++) b._Process(Passo);
			int antes = corpo?.Frame ?? -1;
			b.CapaAoVento = true;
			b._Process(Passo);
			int ligado = corpo?.Frame ?? -1;
			b.CapaAoVento = false;
			b._Process(Passo);
			int desligado = corpo?.Frame ?? -1;
			return (antes == 1 && ligado == 1 && desligado == 1,
					$"quadro do corpo (`{corpo?.Animation}`) aos 0,15 s: {antes}; um passo depois de ligar o vento: {ligado}; e de desligar: {desligado}");
		}
		finally { b.QueueFree(); }
	}

	// =====================================================================
	// W1-W7 -- no mundo
	// =====================================================================
	private async Tarefa OMundo()
	{
		bool comServidor = await Ate(() => S != null, 60);
		if (!Montagem("o servidor deste processo existe (`--host`)", comServidor)) return;
		bool pronto = await Ate(() => C is { Connected: true, LocalId: > 0 } && World.Instancia?.PosicaoLocal != null
									  && World.Instancia?.CorpoDeTeste(C!.LocalId) != null, 60);
		if (!Montagem("em 60 s o cliente conectou, o mundo nasceu e o meu corpo esta na tela", pronto)) return;
		if (!Montagem("o servidor deste mundo roda neste processo", S is { Running: true }, "porta tomada: nada foi forcado")) return;
		GameClient cli = C!;
		GameServer srv = S!;
		_eu = cli.LocalId;

		// O QUE SO SERVE A FOTO NAO SEGURA A REGUA: o aquecimento, o meio-dia e a fila do povoamento sao esperados, e o que nao vier vira nota
		if (!await Ate(() => Aquecimento.Terminou && Aquecimento.Ensaiou, 45)) Nota("o aquecimento nao terminou em 45 s");
		srv.CravarMeioDiaDaVariedade(_eu);
		Iluminacao? ceu = World.Instancia!.GetNodeOrNull<Iluminacao>("Iluminacao");
		double desde = -1;
		bool claro = await Ate(() =>
		{
			if (ceu is not { TempoQueFaz.Ativo: false } || Iluminacao.ForcaDaNoite() > 0.05f) desde = -1;
			else if (desde < 0) desde = Agora;
			return desde >= 0 && Agora - desde >= 2;
		}, 30);
		if (!claro) Nota($"o ceu nao ficou limpo e de dia em 30 s (noite {Iluminacao.ForcaDaNoite():0.00}): as fotos podem sair escuras");
		if (!await Ate(() => srv.PorNascerNoPovoamentoDeTeste == 0, 40)) Nota($"{srv.PorNascerNoPovoamentoDeTeste} corpo(s) ainda na fila do povoamento");

		// ---- O PALCO: eu de capuz, e o outro de capuz a leste ----
		bool vesti = srv.PalcoCapa_Vestir(_eu, Capuz);
		_outro = srv.PalcoCapa_Forjar(_eu, new Vec2(TilesDoOutro * ZoneCollision.TileSize, 0), Capuz);
		bool vestidos = vesti && _outro != 0
						&& await Ate(() => Camada(VisualDe(_eu), Capuz) is { Visible: true } && Camada(VisualDe(_outro), Capuz) is { Visible: true }, 15);
		if (!Montagem("o meu boneco e o do corpo alheio (forjado a 3 tiles) estao de `Clothes_HoodedCloak` na tela", vestidos,
					  $"vesti {vesti}; outro {_outro}; meu {Camadas(VisualDe(_eu))}; dele {Camadas(VisualDe(_outro))}"))
			return;
		await Segundos(1.0);   // a roupa assenta

		await OOutroSentado(srv);
		await OOutroDePe(srv);
		await OMeuCorpo(cli, srv);
		await AsNoveNoMundo(cli, srv);   // (2026-12-06, o pedido 295) W8-W12
		await APranchaDasNove();

		var faltam = FotosDoDono.Where(f => !_fotosGravadas.Contains(f)).ToList();
		Montagem("as tres fotos foram gravadas nesta rodada", faltam.Count == 0, faltam.Count == 0 ? "todas" : "faltam: " + string.Join(", ", faltam));
		var faltamDasNove = FotosDasNove.Where(f => !_fotosGravadas.Contains(f)).ToList();
		Montagem("(o pedido 295) as duas fotos das capas sem balanco desenhado e a prancha das nove foram gravadas nesta rodada",
				 faltamDasNove.Count == 0, faltamDasNove.Count == 0 ? "todas" : "faltam: " + string.Join(", ", faltamDasNove));
	}

	/// <summary>W5 e W4: o corpo alheio senta (o snapshot traz a pose); sem a aura e com ela, a capa no tempo desenhado.</summary>
	private async Tarefa OOutroSentado(GameServer srv)
	{
		srv.PalcoCapa_Meditar(_outro, true);
		bool sentou = await Ate(() => VisualDe(_outro) is { EstadoDeTeste: "meditate" } v && Camada(v, Capuz) is { Visible: true }, 8);
		if (!Montagem("(sentado) o corpo alheio senta no servidor e o boneco dele chega em `meditate`", sentou,
					  $"servidor {srv.PalcoCapa_Estado(_outro)}; boneco {VisualDe(_outro)?.EstadoDeTeste}"))
			return;
		(bool w5, string d5) = NoMundo(_outro, Ritmo.Desenhado, querVento: false);
		Regua("W5", w5, d5);
		await FotoDoDono(FotosDoDono[0]);

		bool aura = srv.PalcoCapa_Carregar(_outro, true);
		bool chegou = await Ate(() => VisualDe(_outro) is { CapaAoVento: true, EstadoDeTeste: "meditate" }, 5);
		(bool w4, string d4) = NoMundo(_outro, Ritmo.Desenhado, querVento: true);
		Regua("W4", aura && chegou && w4, $"aura no servidor {aura}; o bit chegou sentado {chegou}; {d4}");
	}

	/// <summary>W3, W7 e W6: o corpo alheio levanta com o C ainda segurado -- ao vento --, e solta o C.</summary>
	private async Tarefa OOutroDePe(GameServer srv)
	{
		srv.PalcoCapa_Meditar(_outro, false);
		bool dePe = await Ate(() => VisualDe(_outro) is { EstadoDeTeste: "default", AndandoDeTeste: false, CapaAoVento: true }
									&& srv.PalcoCapa_Estado(_outro) is { Aura: true }, 8);
		(bool w3, string d3) = NoMundo(_outro, Ritmo.AoVento, querVento: true);
		Regua("W3", dePe && w3, $"de pe com a aura (servidor {srv.PalcoCapa_Estado(_outro)}): {dePe}; {d3}");
		await FotoDoDono(FotosDoDono[2]);

		CharacterVisual.CapaSemVentoDeTeste = true;
		try
		{
			(bool w7, string d7) = NoMundo(_outro, Ritmo.AoVento, querVento: true);
			Regua("W7", dePe && !w7, $"W3 {(w7 ? "PASSOU" : "reprova")}: {d7}");
		}
		finally { CharacterVisual.CapaSemVentoDeTeste = false; }

		bool soltou = !srv.PalcoCapa_Carregar(_outro, false);
		bool apagou = await Ate(() => VisualDe(_outro) is { CapaAoVento: false, EstadoDeTeste: "default" }, 5);
		(bool w6, string d6) = NoMundo(_outro, Ritmo.NoCorpo, querVento: false);
		Regua("W6", soltou && apagou && w6, $"a aura apagou no servidor {soltou}; o bit chegou {apagou}; {d6}");
	}

	/// <summary>W1 e W2: o meu corpo segura o C pelo canal de verdade (o controle de Ki e o tanque pela metade vem do palco da `--diagvizinho`).</summary>
	private async Tarefa OMeuCorpo(GameClient cli, GameServer srv)
	{
		srv.DarControleDeBancada(_eu, 0.5);
		cli.SendCarregar(true);
		_carregando = true;
		bool acendeu = await Ate(() => srv.PalcoCapa_Estado(_eu) is { Aura: true } && VisualDe(_eu) is { CapaAoVento: true, EstadoDeTeste: "default" }, 6);
		(bool w1, string d1) = NoMundo(_eu, Ritmo.AoVento, querVento: true);
		Regua("W1", acendeu && w1, $"servidor {srv.PalcoCapa_Estado(_eu)}; o bit chegou ao meu boneco {acendeu}; {d1}");
		await FotoDoDono(FotosDoDono[1]);

		cli.SendCarregar(false);
		_carregando = false;
		bool apagou = await Ate(() => srv.PalcoCapa_Estado(_eu) is { Carregando: false, Aura: false } && VisualDe(_eu) is { CapaAoVento: false }, 6);
		(bool w2, string d2) = NoMundo(_eu, Ritmo.NoCorpo, querVento: false);
		Regua("W2", apagou && w2, $"servidor {srv.PalcoCapa_Estado(_eu)}; apagou no meu boneco {apagou}; {d2}");
	}

	/// <summary>
	/// A MESMA MEDIDA DO LABORATORIO, num boneco do mundo: o capuz dele contado no relogio do robo, mais o `CapaAoVento` que o caminho de jogo
	/// escreveu nele. Sem o boneco ou sem a camada, reprova (nunca passa calado).
	/// </summary>
	private (bool, string) NoMundo(int id, Ritmo quer, bool querVento)
	{
		if (VisualDe(id) is not { } v) return (false, $"o boneco {id} nao esta na tela");
		Dictionary<string, Medida> m = Medir(v, Capuz);
		(bool ok, string d) = Conferir(m, Capuz, quer);
		return (ok && v.CapaAoVento == querVento, $"`CapaAoVento` {v.CapaAoVento} (quer {querVento}), pose `{v.EstadoDeTeste}`: {d}");
	}

	// =====================================================================
	// W8-W12 -- as capas sem balanco desenhado, no mundo (o pedido 295)
	// =====================================================================
	/// <summary>A capa que o corpo alheio veste nesta familia (parada de um quadro so) e a minha (sem parada): as primeiras de cada lista.</summary>
	private static readonly string CapaDoOutro = CapasDeUmQuadro[0], MinhaCapa = CapasSemParada[0];

	/// <summary>
	/// W8, W9 e W12: o corpo alheio troca o capuz pela `ClothesDaimaouCape` e segura o C (a capa anda no lugar); solta (volta ao `default_*`
	/// de um quadro); e, com o botao do jogo de antes, aperta de novo -- e quando a capa escolhe -- e fica parada. W10 e W11: eu troco pela
	/// `Clothes_Cape`, seguro o C pelo canal de verdade e solto. O caminho e o de jogo: o bit do snapshot (ou o efeito `aura_carga`) ->
	/// `CargaVisual.Definir` -> `CapaAoVento` -> a capa escolhe de novo.
	/// </summary>
	private async Tarefa AsNoveNoMundo(GameClient cli, GameServer srv)
	{
		bool vesti = srv.PalcoCapa_Vestir(_outro, CapaDoOutro) && srv.PalcoCapa_Vestir(_eu, MinhaCapa);
		bool vestidos = vesti && await Ate(() => Camada(VisualDe(_outro), CapaDoOutro) is { Visible: true } && Camada(VisualDe(_eu), MinhaCapa) is { Visible: true }
												 && VisualDe(_outro) is { CapaAoVento: false, EstadoDeTeste: "default", AndandoDeTeste: false }
												 && VisualDe(_eu) is { CapaAoVento: false, EstadoDeTeste: "default", AndandoDeTeste: false }, 15);
		if (!Montagem("(as nove) o corpo alheio esta de `ClothesDaimaouCape` e eu de `Clothes_Cape`, os dois de pe, parados e sem a aura", vestidos,
					  $"vesti {vesti}; meu {Camadas(VisualDe(_eu))} vento {VisualDe(_eu)?.CapaAoVento}; dele {Camadas(VisualDe(_outro))} vento "
					  + $"{VisualDe(_outro)?.CapaAoVento}"))
			return;
		await Segundos(1.0);   // a roupa assenta

		// ---- W8: o corpo alheio segura o C ----
		bool aura = srv.PalcoCapa_Carregar(_outro, true);
		bool chegou = await Ate(() => VisualDe(_outro) is { CapaAoVento: true, EstadoDeTeste: "default", AndandoDeTeste: false }, 6);
		(bool w8, string d8) = AndandoNoMundo(_outro, CapaDoOutro);
		Regua("W8", aura && chegou && w8, $"aura no servidor {aura}; o bit chegou {chegou}; {d8}");
		await FotoDoDono(FotosDasNove[0], PastaDasNove);

		// ---- W9: e solta ----
		bool soltou = !srv.PalcoCapa_Carregar(_outro, false);
		bool apagou = await Ate(() => VisualDe(_outro) is { CapaAoVento: false, EstadoDeTeste: "default" }, 6);
		(bool w9, string d9) = ParadaNoMundo(_outro, CapaDoOutro, "default_");
		Regua("W9", soltou && apagou && w9, $"a aura apagou no servidor {soltou}; o bit chegou {apagou}; {d9}");

		// ---- W12: com o botao ligado ANTES de o C voltar (a capa escolhe quando o vento vira), a W8 reprova ----
		CharacterVisual.CapaParadaAoVentoDeTeste = true;
		try
		{
			bool deNovo = srv.PalcoCapa_Carregar(_outro, true)
						  && await Ate(() => VisualDe(_outro) is { CapaAoVento: true, EstadoDeTeste: "default", AndandoDeTeste: false }, 6);
			(bool w12, string d12) = AndandoNoMundo(_outro, CapaDoOutro);
			Regua("W12", deNovo && !w12, $"a aura acendeu de novo e o bit chegou {deNovo}; W8 {(w12 ? "PASSOU" : "reprova")}: {d12}");
			srv.PalcoCapa_Carregar(_outro, false);
			await Ate(() => VisualDe(_outro) is { CapaAoVento: false }, 6);
		}
		finally { CharacterVisual.CapaParadaAoVentoDeTeste = false; }

		// ---- W10 e W11: o meu corpo, pelo canal de verdade (o controle de Ki e o tanque pela metade de novo: a W1 encheu o tanque) ----
		srv.DarControleDeBancada(_eu, 0.5);
		cli.SendCarregar(true);
		_carregando = true;
		bool acendeu = await Ate(() => srv.PalcoCapa_Estado(_eu) is { Aura: true }
									   && VisualDe(_eu) is { CapaAoVento: true, EstadoDeTeste: "default", AndandoDeTeste: false }, 6);
		(bool w10, string d10) = AndandoNoMundo(_eu, MinhaCapa);
		Regua("W10", acendeu && w10, $"servidor {srv.PalcoCapa_Estado(_eu)}; o bit chegou ao meu boneco {acendeu}; {d10}");
		await FotoDoDono(FotosDasNove[1], PastaDasNove);

		cli.SendCarregar(false);
		_carregando = false;
		bool apaguei = await Ate(() => srv.PalcoCapa_Estado(_eu) is { Carregando: false, Aura: false } && VisualDe(_eu) is { CapaAoVento: false }, 6);
		(bool w11, string d11) = ParadaNoMundo(_eu, MinhaCapa, "walk_");
		Regua("W11", apaguei && w11, $"servidor {srv.PalcoCapa_Estado(_eu)}; apagou no meu boneco {apaguei}; {d11}");
	}

	/// <summary>A medida do laboratorio num boneco do mundo: a capa dele gira os 4 quadros do `walk_*` no ciclo do vento, com a `CapaAoVento` acesa.</summary>
	private (bool, string) AndandoNoMundo(int id, string capa)
	{
		if (VisualDe(id) is not { } v) return (false, $"o boneco {id} nao esta na tela");
		Medida? m = Medir(v, capa).TryGetValue(capa, out Medida x) ? x : null;
		return (v.CapaAoVento && AndaNoLugar(m, "walk_"), $"`CapaAoVento` {v.CapaAoVento}, pose `{v.EstadoDeTeste}`: {Relato(capa, m)} (quer `walk_*` a "
														   + $"{4 / RitmoDoVento:0.#}/s)");
	}

	/// <summary>...e a parada: sem a `CapaAoVento`, a capa nao troca de quadro na janela, esta no quadro 0 e na animacao de antes (pelo prefixo).</summary>
	private (bool, string) ParadaNoMundo(int id, string capa, string prefixo)
	{
		if (VisualDe(id) is not { } v) return (false, $"o boneco {id} nao esta na tela");
		Medida? m = Medir(v, capa).TryGetValue(capa, out Medida x) ? x : null;
		int quadro = Camada(v, capa)?.Frame ?? -1;
		bool ok = !v.CapaAoVento && m is { Trocas: 0 } y && y.Anim.StartsWith(prefixo, StringComparison.Ordinal) && quadro == 0;
		return (ok, $"`CapaAoVento` {v.CapaAoVento}, pose `{v.EstadoDeTeste}`: {Relato(capa, m)}, quadro {quadro} (quer `{prefixo}*` parada no quadro 0)");
	}

	// =====================================================================
	// A PRANCHA DAS NOVE (o pedido 295) -- so registro pro dono
	// =====================================================================
	/// <summary>O lado da cela da prancha em pixels do palco, o zoom dele (192 px a 3x mostram 64 px do mundo) e a faixa entre as celas.</summary>
	private const int LadoDaCela = 192, FaixaDaPrancha = 8;
	private const float ZoomDaPrancha = 3f;

	// (2026-12-18, o pedido 440) A ordem real vem da arvore, inclusive quando uma peca troca de vaga.
	// (2026-12-18, o pedido 442) A mesma vaga passa de chapeu para capuz e de volta a roupa comum.
	private async Tarefa Chapeus442()
	{
		string[] chapeus = ["ClothesPimpHat", "Clothes_Heros_Hat", "Clothes_pantsuhat", "Hat", "Marisa Hat"];
		string[] fechados =
		[
			"BobaFett", "Clothes Helmet", "ClothesAssassin", "ClothesNaraku", "Clothes_CelesRobe", "Clothes_Hood", "Clothes_Hooded Cloak 2",
			"Clothes_HoodedCloak", "Clothes_WhiteandRedMask", "Clothing_WhiteandRedMask", "DarkJango", "Mandalorianhelmet",
			"PredatorMask", "spacesuit", "TechHelm(1)", "Armor/Mandalorian/Boba Fett", "Armor/Mandalorian/Dark Jango", "Armor/Mandalorian/Mandalorian helmet"
		];
		string[] mantidos = ["Clothes_JotaroCap", "Clothes_Turban", "Bardock432/Bandana Bardock", "Clothes_HoodlessCloak"];
		string Folha(string nome) => PastaDasCapas + nome + ".tres";
		Appearance Ficha(string nome, string estilo) => new()
		{
			Corpo = 0, Cabelo = estilo, Roupa = nome == "" ? [new PecaDeRoupa(Traje)] : [new PecaDeRoupa(Traje), new PecaDeRoupa(Folha(nome))],
		};
		var b = Boneco();
		try
		{
			foreach (var (grupo, acima, aparece, id) in new[] { (chapeus, true, true, "C27"), (fechados, false, false, "C28"), (mantidos, false, true, "C29") })
			{
				var erros = new List<string>();
				foreach (string nome in grupo)
				{
					b.Vestir(_cat!, Ficha(nome, "Goku"), "Saiyan", "Male");
					bool ok = _cat!.Roupas.Contains(Folha(nome)) || _cat.EhArmadura(Folha(nome));
					// (2026-12-18, o pedido 444) O verde continua acima das roupas, mas cobre o penteado inteiro.
					bool verCabelo = aparece && nome != "Clothes_Heros_Hat";
					string caminho = Cabelos480.Encaixar(Cabelo, !Geracoes480.OriginaisDaBancada, false);
					var fios = Camada(b, caminho);
					var frente = new List<CharacterVisual.CamadaDeFrente>();
					bool ComCabelo()
					{
						b.PilhaDeFrente(frente);
						return frente.Any(c => c.Quadro is AtlasTexture a && a.Atlas?.ResourcePath == caminho.GetBaseName() + ".png");
					}
					ok &= ComCabelo() == verCabelo;
					for (int i = 0; i < 4; i++)
					{
						b.SetMotion((Facing)i, i % 2 == 1);
						b._Process(0.12);
						ok &= Camada(b, Folha(nome)) is { Visible: true } p && fios != null && fios.Visible == verCabelo
							&& p.ZIndex == fios.ZIndex && (p.GetIndex() > fios.GetIndex()) == acima;
					}
					b.Vestir(_cat!, Ficha("", "Goku"), "Saiyan", "Male");
					if (!ok || !ComCabelo() || !ReferenceEquals(fios, Camada(b, caminho)) || fios is not { Visible: true }) erros.Add(nome);
				}
				Regua(id, erros.Count == 0, $"{grupo.Length} pecas nas quatro direcoes. Divergencias [{string.Join(", ", erros)}]");
			}
		}
		finally { b.QueueFree(); }

		string[] linhas = ["", "ClothesPimpHat", "Clothes_Heros_Hat", "Clothes_Hood", "Clothes Helmet", "ClothesNaraku"];
		const int lado = 160;
		var tela = new SubViewport { Name = "Chapeus442", World2D = new World2D() };
		AddChild(tela);
		try
		{
			tela.Size = new Vector2I(4 * lado, linhas.Length * lado);
			tela.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
			tela.Disable3D = true;
			tela.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
			for (int j = 0; j < linhas.Length; j++)
			for (int i = 0; i < 4; i++)
			{
				var canto = new Vector2(i * lado, j * lado);
				tela.AddChild(new ColorRect { Position = canto, Size = new Vector2(lado, lado), Color = new Color((i + j) % 2 == 0 ? "496a83" : "537890") });
				var vis = new CharacterVisual { Position = canto + new Vector2(lado / 2, lado / 2), Scale = Vector2.One * 4 };
				tela.AddChild(vis);
				vis.SetProcess(false);
				vis.Vestir(_cat!, Ficha(linhas[j], "Spiked2"), "Saiyan", "Male");
				vis.SetMotion((Facing)i, false);
				vis.SetPose(Protocol.Pose.Normal);
				vis._Process(0.4);
			}
			using var img = await FotoDoPalco(tela);
			Regua("C30", img.SavePng(Geracoes480.OriginaisDaBancada ? "user://dcapa-442-roupas.png" : "user://dcapa-480-roupas.png") == Error.Ok,
				"seis linhas nas quatro direcoes");
		}
		finally { tela.QueueFree(); }
	}

	// (2026-12-20, o pedido 475) Foto dos corpos e amostra isolada da propria camada com o material que ela recebeu.
	private void ConferirCapas480()
	{
		var fora = new List<string>();
		foreach (bool jovem in new[]{ false, true })
		foreach (string capa in VisualCatalog.Capas)
		{
			var b = Boneco();
			try
			{
				b.Vestir(_cat!, new Appearance { Cabelo="Goku", Jovem480=jovem, Roupa=[new PecaDeRoupa(capa)] }, "Saiyan", "Male");
				b.MostrarRabo(true);
				var corpo = b.CamadasDeTeste().First(c => c.Nome=="corpo").Sprite.SpriteFrames;
				var manto = Camada(b, capa)!;
				var roupa = manto.SpriteFrames;
				bool certo = manto.GetIndex() > Camada(b,CharacterVisual.SpriteDoRabo)!.GetIndex()
					&& roupa.HasMeta("g480") && corpo.HasMeta("g480") && b.Jovem480==jovem;
				foreach (string pose in Geracoes480.Poses.Keys)
				{
					int n = corpo.GetFrameCount(pose);
					if (!roupa.HasAnimation(pose) || n != roupa.GetFrameCount(pose)) { certo=false; break; }
					for(int k=0;k<n;k++) certo &= roupa.GetFrameDuration(pose,k)==corpo.GetFrameDuration(pose,k);
				}
				if(!certo) fora.Add(capa + (jovem ? " jovem" : " adulto"));
			}
			finally { b.QueueFree(); }
		}
		Regua("C32", fora.Count == 0 && VisualCatalog.Capas.Count>0, $"{VisualCatalog.Capas.Count} capas nas duas idades, divergencias [{string.Join(", ", fora)}]");
	}

	private async Tarefa PaletaDaCauda475(bool nova = false)
	{
		(string Id, string Sombra, string Luz)[] casos =
		[
			("", "4b280e", "763f16"), ("ssj1", "b7b720", "dada26"), ("ssj2", "b7b720", "dada26"), ("ssj3", "b7b720", "dada26"),
			("legendary", "678d1a", "7ba81f"), ("ssg", "bc0811", "e00a14"), ("blue", "2b7ba7", "3392c7"), ("blue_evolution", "072476", "082b8d"),
			("rose", "b0487c", "d15694"), ("beast", "e7ebf5", "ffffff"), ("ui_perfected", "eaeffc", "ffffff"), ("ultra_ego", "762aa0", "8c32be")
		];
		if (nova)
		{
			for(int i=1; i<=3; i++) casos[i]=(casos[i].Id,"ff9342","ffde24");
			casos = [..casos, ("ssj4","330000","990000"), ("grade2","ff9342","ffde24"), ("grade3","ff9342","ffde24"), ("ssj1", "b7b720","dada26")];
		}
		const int lado = 200;
		int altura = lado * ((casos.Length+3)/4);
		var esperados = new (int Sombra, int Luz)[casos.Length];
		var tela = new SubViewport { World2D = new World2D(), Size = new Vector2I(4 * lado, altura + 32), Disable3D = true };
		AddChild(tela);
		tela.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
		tela.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
		try
		{
			var falhas = new List<string>();
			for (int i = 0; i < casos.Length; i++)
			{
				string id = casos[i].Id;
				var canto = new Vector2((i % 4) * lado, (i / 4) * lado);
				tela.AddChild(new ColorRect { Position = canto, Size = new Vector2(lado, lado), Color = new Color((i + i / 4) % 2 == 0 ? "496a83" : "537890") });
				var pai = new Node2D { Position = canto + new Vector2(lado / 2, lado / 2), Scale = new Vector2(5, 5) };
				tela.AddChild(pai);
				var v = new CharacterVisual();
				pai.AddChild(v);
				v.SetProcess(false);
				v.Vestir(_cat!, new Appearance { Cabelo = "Goku", Jovem480 = nova && (i%2==1 || id=="ssj4"),
					Roupa = [new PecaDeRoupa("res://Assets/Sprites/Clothes/Clothes_TankTopandPants.tres")] },
					"Saiyan", "Male");
				v.MostrarRabo(true);
				var forma = id.Length == 0 ? null : Jandirus.Core.Forms.Catalogo.Def(id);
				if (id.Length > 0 && forma == null) falhas.Add(id + " ausente");
				v.CorpoDaForma(forma);
				if(nova && i==casos.Length-1) v.MarcarFormaDominada(true);
				v.VestirCabeloDaForma(forma);
				if (i % 2 == 0)
				{
					v.MostrarRabo(false);
					if (id=="ssj4")
					{
						if (Camada(v,CharacterVisual.SpriteDoRabo) is not { Visible:true }) falhas.Add(id + " sem cauda");
					}
					else if (Camada(v, CharacterVisual.SpriteDoRabo) != null) falhas.Add(id + " amputada");
					v.MostrarRabo(true);
				}
				v.SetMotion(Facing.South, false);
				v.SetPose(Protocol.Pose.Normal);
				v._Process(0.4);
				if (Camada(v, CharacterVisual.SpriteDoRabo) is not { Visible: true } rabo) { falhas.Add(id + " invisivel"); continue; }
				var tex = rabo.SpriteFrames.GetFrameTexture("walk_south", 0);
				esperados[i] = (25,10);
				if (nova)
				{
					if (rabo.SpriteFrames != FolhasPresas.Original(CharacterVisual.SpriteDoRabo))
						falhas.Add(id + " recurso diferente de Tail.tres");
					using var cinza=tex.GetImage();
					int escuros=0, claros=0;
					for(int y=0;y<32;y++) for(int x=0;x<32;x++)
					{
						Color pix=cinza.GetPixel(x,y);
						if(pix.A8==0) continue;
						if(pix.R8==122) escuros++;
						if(pix.R8==192) claros++;
					}
					if ((escuros,claros)!=esperados[i]) falhas.Add(id + " mudou os pixels do original");
				}
				// Mede os 35 pixels de Tail.png isoladamente. O recorte fica ligado no boneco vestido.
				var amostra = (ShaderMaterial)rabo.Material.Duplicate();
				Geracoes480.OcluirRaiz(amostra, null, null, Vector2.Zero);
				tela.AddChild(new Sprite2D
				{
					Position = new Vector2(16 + i * 32, altura + 16), Texture = tex, Material = amostra
				});
			}
			using var img = await FotoDoPalco(tela);
			using var foto = img.GetRegion(new Rect2I(0, 0, lado * 4, altura));
			bool salva = foto.SavePng(nova ? "user://dcapa-480-formas.png" : "user://dcapa-475-formas.png") == Error.Ok;
			for (int i = 0; i < casos.Length; i++)
			{
				(string id, string sombra, string luz) = casos[i];
				int sombras = 0, luzes = 0;
				for (int y = altura; y < altura + 32; y++)
				for (int x = i * 32; x < (i + 1) * 32; x++)
				{
					Color pixel = img.GetPixel(x, y);
					bool Perto(Color c) => Math.Abs(pixel.R8 - c.R8) <= 1 && Math.Abs(pixel.G8 - c.G8) <= 1 && Math.Abs(pixel.B8 - c.B8) <= 1;
					if (Perto(new Color(sombra))) sombras++;
					if (Perto(new Color(luz))) luzes++;
				}
				if ((sombras,luzes)!=esperados[i]) falhas.Add($"{id} {sombras}/{luzes} pedido {esperados[i]}");
			}
			Regua(nova?"C33":"C31", salva && falhas.Count == 0, falhas.Count == 0 ? $"{casos.Length} paletas, seis regeneracoes" : string.Join(", ", falhas));
		}
		finally { tela.QueueFree(); }
	}

	private async Tarefa Cauda440()
	{
		const string roupa = "res://Assets/Sprites/Clothes/ClothesNaraku.tres";
		const string capa = "res://Assets/Sprites/Clothes/ItemPiccoloCape.tres";
		const string justa = "res://Assets/Sprites/Clothes/Clothes_TankTopandPants.tres";
		const string cauda = CharacterVisual.SpriteDoRabo;
		Appearance Ficha(params string[] pecas) => new() { Corpo = 0, Cabelo = "Spiked2", Roupa = pecas.Select(f => new PecaDeRoupa(f)).ToList() };
		var b = Boneco();
		bool com = true, sem = true;
		bool Antes(string a, string z) => Camada(b, a) is { } x && Camada(b, z) is { } y && x.GetIndex() < y.GetIndex() && x.ZIndex == y.ZIndex;
		try
		{
			foreach (string manto in VisualCatalog.Capas)
			{
				b.Vestir(_cat!, Ficha(manto, roupa, justa), "Saiyan", "Male");
				b.MostrarRabo(true);
				com &= Antes(roupa, justa) && Antes(justa, cauda) && Antes(cauda, manto);
				b.CorpoDaForma(Jandirus.Core.Forms.CorpoDeForma.Ssj4);
				com &= Camada(b, cauda) is { Visible: true } && Antes(justa, cauda) && Antes(cauda, manto)
					&& b.TintaDoRaboDeTeste is { } rubra && rubra.IsEqualApprox(new Vector3(0.6f, 0f, 0f));
				b.CorpoDaForma(Jandirus.Core.Forms.CorpoDeForma.Nenhum);
				com &= Camada(b, cauda) is { Visible: true } && Antes(justa, cauda) && Antes(cauda, manto);
				b.Vestir(_cat!, Ficha(justa, manto, roupa), "Halfbreed", "Male");
				com &= Antes(justa, roupa) && Antes(roupa, cauda) && Antes(cauda, manto);
				b.MostrarRabo(false);
				sem &= Camada(b, cauda) == null && Antes(justa, manto) && Antes(manto, roupa);
				b.MostrarRabo(true);
				com &= Antes(roupa, cauda) && Antes(cauda, manto);
			}
		}
		finally { b.QueueFree(); }
		Regua("C24", com && VisualCatalog.Capas.Count > 0, $"{VisualCatalog.Capas.Count} capas");
		Regua("C26", sem, "a pelagem e a perda da cauda");

		// Seis linhas em quatro direcoes. Para cada roupa a linha impar nao tem cauda e a par tem.
		const int lado = 200, zoom = 5;
		var tela = new SubViewport { Name = "Cauda440", World2D = new World2D() };
		AddChild(tela);
		try
		{
			tela.Size = new Vector2I(4 * lado, 6 * lado);
			tela.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
			tela.Disable3D = true;
			tela.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
			for (int j = 0; j < 6; j++)
			for (int i = 0; i < 4; i++)
			{
				var canto = new Vector2(i * lado, j * lado);
				tela.AddChild(new ColorRect { Position = canto, Size = new Vector2(lado, lado), Color = new Color(i % 2 == 0 ? "567894" : "64869e") });
				var pai = new Node2D { Position = canto + new Vector2(lado / 2, lado / 2), Scale = new Vector2(zoom, zoom) };
				tela.AddChild(pai);
				var vis = new CharacterVisual();
				pai.AddChild(vis);
				vis.SetProcess(false);
				vis.Vestir(_cat!, j < 2 ? Ficha(justa) : j < 4 ? Ficha(roupa) : Ficha(roupa, capa), "Saiyan", "Male");
				vis.MostrarRabo(j % 2 == 1);
				vis.SetMotion((Facing)i, false);
				vis.SetPose(Protocol.Pose.Normal);
				vis._Process(0.4);
			}
			using var img = await FotoDoPalco(tela);
			bool salvo = img.SavePng("user://dcapa-440-pilha.png") == Error.Ok;
			int porCima = 0, porBaixo = 0, erros = 0;
			for (int i = 0; i < 4; i++)
			for (int y = 0; y < 32; y++)
			for (int x = 0; x < 32; x++)
			{
				uint Cor(int linha) => img.GetPixel(i * lado + 22 + x * zoom, linha * lado + 22 + y * zoom).ToRgba32();
				if (Cor(0) == Cor(1) || Cor(0) == Cor(2) || Cor(1) == Cor(2)) continue;
				porCima++;
				if (Cor(3) != Cor(1)) erros++;
				if (Cor(4) == Cor(2) || Cor(4) == Cor(1)) continue;
				porBaixo++;
				if (Cor(5) != Cor(4)) erros++;
			}
			Regua("C25", salvo && porCima > 0 && porBaixo > 0 && erros == 0, $"{porCima} sobre a roupa, {porBaixo} sob a capa, {erros} erros");
		}
		finally { tela.QueueFree(); }
	}

	/// <summary>
	/// A PRANCHA `06_prancha_nove_capas.png`: uma capa por linha (na ordem de `AsNove`), o boneco de pe virado pro leste com a `CapaAoVento`.
	/// A primeira cela e o ANTES (o botao `CapaParadaAoVentoDeTeste`: a capa parada); as quatro seguintes sao os quatro quadros seguidos do
	/// vento, um a cada 0,025 s. O boneco fica num palco proprio (`SubViewport`, o molde da `RoboDoSocoDeLado`) com o `_Process` na mao do
	/// robo, entao cada cela e um instante exato; e o corpo ja esta no ultimo quadro da piscada (de 0,3 s em diante, por 3 s): nas celas so a
	/// capa muda. So registro -- nenhuma regua depende dela, e a montagem das fotos diz se ela gravou.
	/// </summary>
	private async Tarefa APranchaDasNove()
	{
		if (_cat == null || DisplayServer.GetName() == "headless")
		{
			Nota("sem a prancha das nove (sem o catalogo, ou headless nao desenha)");
			return;
		}
		var tela = new SubViewport { Name = "PalcoDaPrancha", World2D = new World2D() };
		AddChild(tela);
		// as propriedades DEPOIS de entrar na arvore, e o filtro do jogo (nearest) -- a licao da `RoboDoSocoDeLado`
		tela.Size = new Vector2I(LadoDaCela, LadoDaCela);
		tela.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
		tela.TransparentBg = false;
		tela.Disable3D = true;
		tela.RenderTargetClearMode = SubViewport.ClearMode.Always;
		tela.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
		var centro = new Vector2(400, 300);
		var palco = new Node2D { Name = "Palco" };
		tela.AddChild(palco);
		palco.AddChild(new ColorRect
		{
			Name = "Fundo", Color = new Color(0.45f, 0.55f, 0.35f), Position = centro - new Vector2(200, 200), Size = new Vector2(400, 400), ZIndex = -100,
		});
		tela.AddChild(new Camera2D { Name = "Camera", Position = centro, Zoom = new Vector2(ZoomDaPrancha, ZoomDaPrancha) });

		const int Celas = 5;
		int passo = LadoDaCela + FaixaDaPrancha;
		var cela = new Rect2I(0, 0, LadoDaCela, LadoDaCela);
		Image prancha = Image.CreateEmpty(Celas * passo - FaixaDaPrancha, AsNove.Length * passo - FaixaDaPrancha, false, Image.Format.Rgba8);
		prancha.Fill(new Color(0.12f, 0.12f, 0.12f));
		try
		{
			for (int i = 0; i < AsNove.Length; i++)
			{
				var corpo = new Node2D { Name = "Corpo", Position = centro };
				palco.AddChild(corpo);
				var vis = new CharacterVisual { Name = "Visual" };
				corpo.AddChild(vis);
				vis.SetProcess(false);
				vis.Vestir(_cat, new Appearance { Corpo = 0, Cabelo = "Goku", Roupa = [new PecaDeRoupa(AsNove[i])] }, "Saiyan", "Male");
				vis.SetMotion(Facing.East, false);
				vis.SetPose(Protocol.Pose.Normal);
				vis._Process(0.4);                                  // o corpo no ultimo quadro da piscada; o vento no comeco do ciclo de 0,1 s
				CharacterVisual.CapaParadaAoVentoDeTeste = true;    // o ANTES: a capa escolhe com o botao ligado
				try
				{
					vis.CapaAoVento = true;
					vis._Process(0.0125);
					prancha.BlitRect(await FotoDoPalco(tela), cela, new Vector2I(0, i * passo));
				}
				finally { CharacterVisual.CapaParadaAoVentoDeTeste = false; }
				vis.CapaAoVento = false;                            // o DEPOIS: a capa escolhe de novo, sem o botao
				vis.CapaAoVento = true;
				for (int k = 0; k < 4; k++)
				{
					vis._Process(k == 0 ? 0.1 : 0.025);             // aos 0,5125 / 0,5375 / 0,5625 / 0,5875 s: os quatro quadros do ciclo
					prancha.BlitRect(await FotoDoPalco(tela), cela, new Vector2I((k + 1) * passo, i * passo));
				}
				Nota($"prancha 06, linha {i + 1}: {Curto(AsNove[i])} (ANTES | os quatro quadros seguidos do vento)");
				corpo.QueueFree();
				await Quadros(1);
			}
		}
		finally
		{
			CharacterVisual.CapaParadaAoVentoDeTeste = false;
			tela.QueueFree();
		}

		string pasta = ProjectSettings.GlobalizePath(PastaDasNove);
		DirAccess.MakeDirRecursiveAbsolute(pasta);
		string caminho = $"{pasta}/{FotosDasNove[2]}.png";
		if (prancha.SavePng(caminho) != Error.Ok) { Nota($"a prancha `{caminho}` nao gravou"); return; }
		_fotosGravadas.Add(FotosDasNove[2]);
		Nota($"foto: {caminho}");
	}

	/// <summary>O que o palco da prancha desenhou, tres quadros desenhados depois (o `SubViewport` so tem a imagem nova depois de desenhar).</summary>
	private async System.Threading.Tasks.Task<Image> FotoDoPalco(SubViewport tela)
	{
		await Desenhados(3);
		Image img = tela.GetTexture().GetImage();
		img.Convert(Image.Format.Rgba8);
		return img;
	}

	// =====================================================================
	// A MEDIDA
	// =====================================================================
	private enum Ritmo { Desenhado, NoCorpo, AoVento }

	/// <summary>O que uma camada fez na janela, e o que a folha dela e a do corpo dizem que ela faria em cada um dos tres ritmos.</summary>
	private readonly record struct Medida(string Anim, int Quadros, double CicloDaFolha, string AnimDoCorpo, double CicloDoCorpo, double Pernada,
										  bool Sincronizada, int Trocas)
	{
		public double Previsto(Ritmo r) => Quadros <= 1 || !Sincronizada ? 0 : r switch
		{
			Ritmo.Desenhado => Janela / CicloDaFolha * Quadros,
			Ritmo.AoVento => Janela / RitmoDoVento * Quadros,
			_ => Janela * Pernada / CicloDoCorpo * Quadros,
		};
	}

	/// <summary>
	/// CONTA AS TROCAS DE QUADRO das camadas destas folhas, chamando o `_Process` de producao com o passo fixo pela janela inteira -- tudo na
	/// mesma passada do motor, entao nada de fora (snapshot, outra pose) entra no meio.
	/// </summary>
	private static Dictionary<string, Medida> Medir(CharacterVisual v, params string[] folhas)
	{
		var camadas = new Dictionary<string, AnimatedSprite2D>();
		foreach (string f in folhas)
			if (Camada(v, f) is { } s) camadas[f] = s;
		AnimatedSprite2D? corpo = v.CamadasDeTeste().FirstOrDefault(c => c.Nome == "corpo").Sprite;
		string animCorpo = corpo?.Animation.ToString() ?? "";
		double cicloCorpo = corpo?.SpriteFrames is { } fc ? CicloDe(fc, corpo.Animation) : 0;
		double pernada = v.RitmoDaPernadaDeTeste;

		var antes = new Dictionary<string, int>();
		var trocas = new Dictionary<string, int>();
		foreach ((string f, AnimatedSprite2D s) in camadas) { antes[f] = s.Frame; trocas[f] = 0; }
		int passos = (int)Math.Round(Janela / Passo);
		for (int k = 0; k < passos; k++)
		{
			v._Process(Passo);
			foreach ((string f, AnimatedSprite2D s) in camadas)
			{
				if (s.Frame != antes[f]) trocas[f]++;
				antes[f] = s.Frame;
			}
		}

		var fora = new Dictionary<string, Medida>();
		foreach ((string f, AnimatedSprite2D s) in camadas)
		{
			SpriteFrames? sf = s.SpriteFrames;
			bool tem = sf != null && sf.HasAnimation(s.Animation);
			fora[f] = new Medida(s.Animation.ToString(), tem ? sf!.GetFrameCount(s.Animation) : 0, tem ? CicloDe(sf!, s.Animation) : 0,
								 animCorpo, cicloCorpo, pernada, s.GetMeta("sync", true).AsBool() && s.Visible, trocas[f]);
		}
		return fora;
	}

	/// <summary>A contagem desta folha bate com o ritmo pedido (e, com o numero, o que os outros dois ritmos dariam).</summary>
	private static (bool, string) Conferir(Dictionary<string, Medida> m, string folha, Ritmo quer)
	{
		string quem = folha.GetFile().GetBaseName();
		if (!m.TryGetValue(folha, out Medida x)) return (false, $"`{quem}` nao esta no boneco");
		double previsto = x.Previsto(quer);
		bool ok = x.Quadros > 1 && x.Sincronizada && Math.Abs(x.Trocas - previsto) <= Folga;
		return (ok, $"`{quem}` em `{x.Anim}` ({x.Quadros} quadros, ciclo {x.CicloDaFolha:0.000} s; corpo `{x.AnimDoCorpo}` {x.CicloDoCorpo:0.000} s): "
				  + $"{x.Trocas} trocas em {Janela:0.0} s = {x.Trocas / Janela:0.#}/s, quer {quer} {previsto:0.#} "
				  + $"(desenhado {x.Previsto(Ritmo.Desenhado):0.#}, no corpo {x.Previsto(Ritmo.NoCorpo):0.#}, ao vento {x.Previsto(Ritmo.AoVento):0.#})");
	}

	/// <summary>O ciclo de uma animacao pela FOLHA: soma dos delays sobre a velocidade (a conta do `SpriteFrames`).</summary>
	private static double CicloDe(SpriteFrames f, StringName anim)
	{
		double vel = Math.Max(f.GetAnimationSpeed(anim), 0.01), total = 0;
		for (int i = 0; i < f.GetFrameCount(anim); i++) total += f.GetFrameDuration(anim, i) / vel;
		return total;
	}

	private static double CicloDoCorpo(CharacterVisual v) =>
		v.CamadasDeTeste().FirstOrDefault(c => c.Nome == "corpo").Sprite is { SpriteFrames: { } f } s ? CicloDe(f, s.Animation) : 0;

	/// <summary>A camada que veste esta folha (a meta `src` que o `Trocar` escreve), ou nulo.</summary>
	private static AnimatedSprite2D? Camada(CharacterVisual? v, string folha)
	{
		if (v == null || !IsInstanceValid(v)) return null;
		foreach ((string _, AnimatedSprite2D s) in v.CamadasDeTeste())
			if (s.GetMeta("src", "").AsString() == folha) return s;
		return null;
	}

	private static string Camadas(CharacterVisual? v) => v == null ? "(sem boneco)" : string.Join(",", v.CamadasAcesasDeTeste());

	private static CharacterVisual? VisualDe(int id) => World.Instancia?.CorpoDeTeste(id)?.GetNodeOrNull<CharacterVisual>("Visual");

	// =====================================================================
	// AS FOTOS E AS ESPERAS
	// =====================================================================
	/// <summary>A FOTO PRO DONO: a tela inteira, em `Trailer/bruto/pedido286/capa/` -- ou na pasta dada (o pedido 295). A pasta nasce aqui.</summary>
	private async Tarefa FotoDoDono(string nome, string onde = "res://Trailer/bruto/pedido286/capa")
	{
		await Desenhados(3);
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) { Nota($"sem a foto `{nome}` (headless nao renderiza)"); return; }
		img.Convert(Image.Format.Rgba8);
		string pasta = ProjectSettings.GlobalizePath(onde);
		DirAccess.MakeDirRecursiveAbsolute(pasta);
		string caminho = $"{pasta}/{nome}.png";
		if (img.SavePng(caminho) != Error.Ok) { Nota($"a foto `{caminho}` nao gravou"); return; }
		_fotosGravadas.Add(nome);
		Nota($"foto: {caminho}");
	}

	private async Tarefa Quadros(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
	}

	/// <summary>Espera N quadros DESENHADOS, ate o prazo (com a janela minimizada o motor nao desenha, e a espera sem prazo nao acabaria).</summary>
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

	private async System.Threading.Tasks.Task<bool> Ate(Func<bool> cond, double segundos)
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
