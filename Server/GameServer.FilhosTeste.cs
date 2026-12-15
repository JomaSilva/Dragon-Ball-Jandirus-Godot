using Godot;
using Jandirus.Core.Races;
using Jandirus.Core.Social;
using Jandirus.Core.Verbos;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// BANCADA `--filhosteste` -- OS FILHOS (adendo 42, 2026-10-17). O dono: *"faça com q seja possivel ter filhos no jogo, entao quando
/// um player chega em nivel relaçao "amor" com outro jogador do sexo oposto, eles possam ter filho"* (o pedido inteiro esta no
/// cabecalho de `GameServer.Filhos.cs`).
///
/// Os pais e os filhos sao JOGADORES que entram pela porta (clientes crus): o pedido e de jogador pra jogador, e o parto e o
/// `CreateChar` de producao.
///
///   A. AS REGRAS DO CORE: quem cruza, quem gera por gravidez, a classe mais rara (e a traducao entre as linhagens do Saiyajin), as
///      linhagens do filho, o BP do pai, e o recem-nascido que nao morre de velhice.
///   B. O PEDIDO: sem amor, nada; amor de um lado so, nada (o defeito `AmorDeUmLadoSoDeTeste` deixa passar); amor dos dois, o verb
///      acende, o pedido vira cartao na tela dela, o "nao" o tira e o "sim" concebe -- um meio-Saiyajin, com a foto do poder.
///   C. AS RECUSAS: mesmo sexo, a mae que ja espera, longe, morto.
///   D. A OFERTA: a conta nova recebe o bebe no fim da lista de slots (o leitor de producao).
///   E. O PARTO: a raca e a idade da ficha nao valem (Half-Saiyan, zero anos), a linhagem escolhida, do lado da mae, com o poder dos
///      pais -- e o bebe sai da fila. Quem chega depois com o mesmo bebe e recusado.
///   F. DOIS SAIYAJINS de linhagens diferentes: as duas linhagens no bebe; no MODO DE RACAS ALEATORIAS o filho nasce Saiyajin, com
///      a classe mais rara dos pais na linhagem que escolheu. E o CONTRA-EXEMPLO `FilhoSemHerancaDeTeste`.
///   G. A RESPOSTA DO DONO (2026-10-17): o Namekuseijin poe um OVO SOZINHO (jovem demais nao poe; um por vez; o Humano nao poe), a
///      oferta do ovo viaja e ele choca pela porta, com o cla de quem o pos, do lado dele; o recem-nascido ainda nao tem filho, e o
///      meio-Saiyajin crescido tem, com a Humana -- outro meio-Saiyajin; o androide de absorcao nao tem filho, e o de energia infinita,
///      com a Saiyajin, gera um meio-Saiyajin. Cada regra nova com o CONTRA-EXEMPLO `Filhos.FilhosComoAntesDeTeste` (as regras de antes).
///      E O OVO NO CHAO (o dono, 2026-10-17: *"tinha um sprite de ovo"*): a obra do ovo do lado de quem o pos, com a arte do DM e no
///      `mundo.json`; o filho nasce do lado do OVO (com quem o pos longe) e o ovo some; um soco quebra o ovo e o bebe se perde. Com o
///      CONTRA-EXEMPLO `Filhos.OvoSemCorpoDeTeste` (o ovo de antes, guardado como a gravidez).
///   H. O DISCO: o bebe a caminho volta igual do `bebes.json`.
///   I. O BEBE (2026-10-18; o dono: *"Saiyajins, meio saiyajins, e humanos filhos de players tenham sempre esse sprite por 1 hora no
///      jogo"*): quem nasce bebe e quem nao, a folha do menino e a da menina, a marca no pacote de aparencia, o relogio que so anda com
///      ele no mundo (e o disco, e o aviso do login), e o crescer. Com os CONTRA-EXEMPLOS `FilhoNasceGrandeDeTeste`,
///      `BebeNaoCresceDeTeste` e `BebeSemMarcaNoPacoteDeTeste`.
///   J. MENOR DE 18 NAO TEM FILHO (2026-12-09, o pedido 355; o dono: *"NAO permita q personagens abaixo de 18 possam ter filhos por
///      motivos obvios"*): a idade pra gerar e 18 pra toda raca (G); quem tem 17 nao pede nem e pedido, e o "sim" revalida; quem volta
///      a ter menos de 18 perde o bebe a caminho -- a mae, o pai, o ovo, e pelo admin --, e so quem fica menor; o parto confere os pais
///      (o pai, e quem pos o ovo); o Neo Tuffle num corpo de crianca e a fusao com uma crianca contam a idade do corpo; a subida varre a
///      fila pela idade gravada; e as falas novas tem ingles. Com os CONTRA-EXEMPLOS `Filhos.IdadeDeAntesDeTeste`,
///      `MenorGuardaOBebeDeTeste` e `PartoSemConferirOsPaisDeTeste`.
/// </summary>
public sealed partial class GameServer
{
	private bool _filhosRodando, _filhosJaRodou;
	private int _flOk, _flFalhou;

	private static readonly string[] ContasDaBancadaDosFilhos =
	[
		"bancada_filhos_goku", "bancada_filhos_chichi", "bancada_filhos_bulma", "bancada_filhos_gohan", "bancada_filhos_atrasado",
		"bancada_filhos_vegeta", "bancada_filhos_gine", "bancada_filhos_tarble", "bancada_filhos_cru",
		"bancada_filhos_piccolo", "bancada_filhos_dende", "bancada_filhos_videl", "bancada_filhos_lapis",
		"bancada_filhos_pan", "bancada_filhos_bardock", "bancada_filhos_nail",   // (2026-12-09, o pedido 355) os dois partos recusados
	];

	/// <summary>
	/// O ROBO `--diagfilho` PRECISA DE UM BEBE NA FILA, e a concepcao tem a bancada dela (esta): o bebe entra direto, com a foto que o
	/// "sim" tiraria. Devolve o id.
	/// </summary>
	internal int PorUmBebeDeTeste(string pai, string mae, string racaDoPai, string racaDaMae, double bpPai, double bpMae)
	{
		string raca = Filhos.RacaDoFilho(racaDoPai, racaDaMae);
		string linhaPai = Filhos.LinhagemDe(racaDoPai, "Normal", "Saiyan"), linhaMae = Filhos.LinhagemDe(racaDaMae, "Normal", "Saiyan");
		var b = new BebeACaminho
		{
			Id = _bebes.Proximo++, ConcebidoEm = NowMs(), Pai = pai, Mae = mae, RacaDoPai = racaDoPai, RacaDaMae = racaDaMae,
			ClasseDoPai = "Normal", ClasseDaMae = "Normal", LinhagemDoPai = linhaPai, LinhagemDaMae = linhaMae,
			BpDoPai = Filhos.BpDoPai(bpPai), BpDaMae = bpMae, Raca = raca, Linhagens = Filhos.LinhagensDoFilho(raca, linhaPai, linhaMae),
		};
		_bebes.Bebes.Add(b);
		SalvarBebes();
		return b.Id;
	}

	/// <summary>O robo `--diagfilho` (a tela do OVO): um ovo na fila, com a foto que o "Pôr um ovo" tiraria. Devolve a oferta dele.</summary>
	internal OfertaDeBebe PorUmOvoDeTeste(string quem, string raca, string classe, double bp)
	{
		BebeACaminho ovo = Filhos.Ovo(_bebes.Proximo++, NowMs(), quem, "", raca, classe, "", bp);
		_bebes.Bebes.Add(ovo);
		SalvarBebes();
		return ovo.Oferta;
	}

	/// <summary>O robo `--diagovo`: o ovo que este corpo pos (o bebe a caminho dele), ou nulo.</summary>
	internal BebeACaminho? OvoDoCorpoDeTeste(int id) =>
		_players.TryGetValue(id, out ServerPlayer? pl) ? BebeDaMae(pl.Assinatura) : null;

	/// <summary>O robo `--diagovo`: a celula do ovo deste corpo no chao, e o id da obra -- ou nulo.</summary>
	internal (int Cx, int Cy, int Obra)? OvoNoChaoDeTeste(int id)
	{
		if (OvoDoCorpoDeTeste(id) is not { } b || OvoNoChao(b) is not { } o) return null;
		(int cx, int cy) = Jandirus.Core.Tech.CatalogoDeObras.Celula(o.X, o.Y);
		return (cx, cy, o.Id);
	}

	/// <summary>O robo `--diagovo`: um soco no ovo deste corpo, dado por ele mesmo, pela pancada de producao (`Estragar`) -- e o que se ouviu.</summary>
	internal List<string> QuebrarOOvoDeTeste(int id)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl) || OvoDoCorpoDeTeste(id) is not { } b || OvoNoChao(b) is not { } o) return [];
		return Ouvir(() => Estragar(o, 1e9, pl));
	}

	/// <summary>O robo `--diagovo`: o ovo do contra-exemplo (o sem corpo) sai da fila.</summary>
	internal void TirarOOvoDoCorpoDeTeste(int id)
	{
		if (OvoDoCorpoDeTeste(id) is { } b) TirarOBebeDaFila(b);
	}

	/// <summary>O robo `--diagfilho`: o ovo que so serviu pra tela sai da fila (o parto dele e da `--filhosteste`).</summary>
	internal void TirarOBebeDaFilaDeTeste(int id)
	{
		if (_bebes.Bebes.Find(b => b.Id == id) is { } b) TirarOBebeDaFila(b);
	}

	/// <summary>O robo `--diagfilho`: quantos bebes a caminho, e o que nasceu nesta conta (raca, idade, classe, potencial escondido).</summary>
	internal int BebesNaFilaDeTeste => _bebes.Bebes.Count;

	internal (string Raca, int Idade, string Classe, double Potencial)? NascidoDeTeste(string conta) =>
		Jogadores.FirstOrDefault(p => string.Equals(p.Conta, conta, StringComparison.OrdinalIgnoreCase)) is { } pl
			? (pl.Ficha.Race, pl.Idade, pl.Ficha.Class, pl.Ficha.hiddenpotential) : null;

	private void AfirmarFl(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _flOk++; GD.Print($"[filhos]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _flFalhou++; GD.PrintErr($"[filhos]   FALHA {nome}   [{detalhe}]"); }
	}

	private void ApagarContasDosFilhos()
	{
		if (_store == null) return;
		foreach (string conta in ContasDaBancadaDosFilhos)
			try
			{
				string caminho = System.IO.Path.Combine(_store.Pasta, conta + ".json");
				if (System.IO.File.Exists(caminho)) System.IO.File.Delete(caminho);
			}
			catch (Exception e) { GD.PushWarning($"[filhos] nao apaguei '{conta}': {e.Message}"); }
	}

	public void RodarBancadaDosFilhos(int porta)
	{
		if (_filhosRodando || _filhosJaRodou) return;
		_filhosRodando = _filhosJaRodou = true;
		_flOk = _flFalhou = 0;
		GD.Print("[filhos] ================ OS FILHOS (dono, 2026-10-17) ================");

		const float T = ZoneCollision.TileSize;
		ApagarContasDosFilhos();
		_bebes = new BebesNoDisco();
		var c = new ClienteCruDeTeste[ContasDaBancadaDosFilhos.Length];
		for (int i = 0; i < c.Length; i++) c[i] = new ClienteCruDeTeste();
		var mesa = new MesaDeClientesCrus(this, porta, c);
		ModoDeRacas modoAntes = ModoDeRacas;
		try
		{
			// ------------------------------------------------------------ as pecas
			CharacterDraft Ficha(string nome, string raca, string genero, string linhagem = "") => new()
			{
				Name = nome, Race = raca, Planet = SorteioDeRaca.PlanetaDaRaca(raca), Gender = genero, Age = 18, ChosenClass = linhagem,
				Porte = "Medium", Backstory = "Personagem da bancada dos filhos, criado por um cliente cru.",
			};
			ServerPlayer? Entrar(int i, CharacterDraft ficha)
			{
				if (!mesa.Entra(c[i]) || !mesa.Loga(c[i], ContasDaBancadaDosFilhos[i])) return null;
				c[i].CriarPersonagem(0, ficha);
				return mesa.Bombeia(() => c[i].NoMundo || c[i].Recusa != null, 8000) && c[i].NoMundo ? mesa.CorpoDe(ContasDaBancadaDosFilhos[i]) : null;
			}
			// O AMOR PELA PORTA DE PRODUCAO: a ficha da pessoa com o convivio que paga a declaracao, e o `Declarar` de sempre.
			void Amar(ServerPlayer de, ServerPlayer por)
			{
				de.Social.Fotografar(por.Assinatura, por.Name, por.Race, por.Genero, por.Idade, NowMs());
				de.Social.Ficha(por.Assinatura)!.Familiaridade = Convivio.FamiliaridadeExigida(Relacao.Amor);
				de.Social.Declarar(por.Assinatura, Relacao.Amor);
			}
			// LADO A LADO E DE FRENTE: o pedido sai pra quem esta na frente (`QuemEstaNaFrente`, o alcance do soco).
			void LadoALado(ServerPlayer a, ServerPlayer b)
			{
				if (b.Zone.Hash != a.Zone.Hash) MoveToZone(b.Id, a.Zone, a.Pos + new Vec2(T, 0));
				b.Pos = a.Pos + new Vec2(T, 0);
				a.Facing = Facing.East;
				b.Facing = Facing.West;
				// MARCADOS UM NO OUTRO: o marcado vem primeiro em `QuemEstaNaFrente` -- as duas Humanas nascem no mesmo berco da Terra.
				a.AlvoId = b.Id;
				b.AlvoId = a.Id;
			}
			bool VeOVerb(ServerPlayer quem, string chave) => RequisitosDosVerbos.Linha(chave) is { } l && l.Requisito.Atende(PosseDe(quem));
			BebeACaminho? BebeDe(ServerPlayer mae) => _bebes.Bebes.Find(b => b.SigMae == mae.Assinatura);

			// ============================================================ A) AS REGRAS DO CORE
			GD.Print("[filhos] -- A) as regras: quem cruza, quem gera, a classe mais rara, a idade zero --");
			AfirmarFl("Humano com Saiyajin da o meio-Saiyajin, a mesma raca da a mesma raca, e o resto NAO cruza (o pedido do dono)",
				Filhos.RacaDoFilho("Human", "Saiyan") == Filhos.MeioSaiyajin && Filhos.RacaDoFilho("Saiyan", "Human") == Filhos.MeioSaiyajin
				&& Filhos.RacaDoFilho("Majin", "Majin") == "Majin" && Filhos.RacaDoFilho("Human", "Majin") == "" && Filhos.RacaDoFilho("Saiyan", "Frost Demon") == "");
			if (_racas is not { } cat) { AfirmarFl("o catalogo de racas carregou", false); return; }
			AfirmarFl("COMO CADA RACA GERA (o 'Breed Type' do proto, e o dono por cima): Humano, Saiyajin e meio-Saiyajin com um par; Frost Demon e Namekuseijin sozinhos, pelo ovo; o Majin dos dois jeitos; o androide de energia infinita com um par, o de absorcao nao",
				Filhos.ComoGera(cat, "Human", false) == ModoDeGerar.Gravidez && Filhos.ComoGera(cat, "Saiyan", false) == ModoDeGerar.Gravidez
				&& Filhos.ComoGera(cat, Filhos.MeioSaiyajin, false) == ModoDeGerar.Gravidez
				&& Filhos.ComoGera(cat, "Frost Demon", false) == ModoDeGerar.Ovo && Filhos.ComoGera(cat, "Namekian", false) == ModoDeGerar.Ovo
				&& Filhos.ComoGera(cat, "Majin", false) == (ModoDeGerar.Gravidez | ModoDeGerar.Ovo)
				&& Filhos.ComoGera(cat, "Android", true) == ModoDeGerar.Gravidez && Filhos.ComoGera(cat, "Android", false) == ModoDeGerar.Nenhum,
				$"{Filhos.PorQueNaoTemFilhoComPar(cat, "Frost Demon", false)} | {Filhos.PorQueNaoTemFilhoComPar(cat, "Android", false)} | {Filhos.PorQueNaoPoeOvo(cat, "Human", false)}");
			BebeACaminho Par(string raca, string cPai, string lPai, string cMae, string lMae) => new()
				{ Raca = raca, ClasseDoPai = cPai, LinhagemDoPai = lPai, ClasseDaMae = cMae, LinhagemDaMae = lMae };
			var rng = new Random(7);
			string eliteLow = Filhos.ClasseDoFilho(cat, Par("Saiyan", "Elite", "Saiyan", "Low-Class", "Saiyan"), "Saiyan", rng);
			string lendPrimal = Filhos.ClasseDoFilho(cat, Par("Saiyan", "Legendary", "Saiyan", "Normal Primal Saiyan", "Primal Saiyan"), "Primal Saiyan", rng);
			string elitePrimal = Filhos.ClasseDoFilho(cat, Par("Saiyan", "Elite", "Saiyan", "Normal Primal Saiyan", "Primal Saiyan"), "Primal Saiyan", rng);
			string eremita = Filhos.ClasseDoFilho(cat, Par("Human", "Peak Human", "", "Ancient Hermit", ""), "", rng);
			string meio = Filhos.ClasseDoFilho(cat, Par(Filhos.MeioSaiyajin, "Elite", "Saiyan", "Normal", ""), "Prodigial", rng);
			AfirmarFl("A CLASSE MAIS RARA DOS PAIS: Elite x Low-Class = Elite; Lendario x Primal comum, na linhagem Primal = Lendario Primal; Elite x Primal comum, na Primal = Primal comum; Peak Human x Ancient Hermit = Ancient Hermit; o meio-Saiyajin nao herda (vazio: a linhagem dele e a classe)",
				eliteLow == "Elite" && lendPrimal == "Legendary Primal Saiyan" && elitePrimal == "Normal Primal Saiyan" && eremita == "Ancient Hermit" && meio == "",
				$"{eliteLow} | {lendPrimal} | {elitePrimal} | {eremita} | '{meio}'");
			AfirmarFl("AS LINHAGENS DO FILHO: as tres do meio-Saiyajin; a dos pais Saiyajins, ou as duas quando diferem; nenhuma no Humano",
				Filhos.LinhagensDoFilho(Filhos.MeioSaiyajin, "Saiyan", "").SequenceEqual(CharacterDraft.EscolhasDeClasse(Filhos.MeioSaiyajin))
				&& Filhos.LinhagensDoFilho("Saiyan", "Saiyan", "Saiyan").SequenceEqual(["Saiyan"])
				&& Filhos.LinhagensDoFilho("Saiyan", "Saiyan", "Primal Saiyan").SequenceEqual(["Saiyan", "Primal Saiyan"])
				&& Filhos.LinhagensDoFilho("Human", "", "").Length == 0);
			AfirmarFl("o BP do pai entra em um quarto, com teto de 10.000 (`Husband_BP`, `Mating.dm:195-196`)",
				Filhos.BpDoPai(400) == 100 && Filhos.BpDoPai(1e6) == Filhos.TetoDoBpDoPai);
			// (2026-12-02, o pedido 281) A MORTE DE VELHICE VIROU SORTEIO de hora em hora, so pra quem chegou ao lifespan (auge x 1,5): a
			// chance do recem-nascido e zero e o sorteio nem o consulta; a do velho e de 10% aos 75 e chega a 100%.
			AfirmarFl("O RECEM-NASCIDO NAO MORRE DE VELHICE: com zero anos o Humano e o Saiyajin estao longe do lifespan e a chance deles e ZERO "
					+ "-- e o velho de verdade tem chance (10% aos 75, 100% aos 1000)",
				!Envelhecimento.ChegouAoFimDaVida("Human", 0) && !Envelhecimento.ChegouAoFimDaVida("Saiyan", 0)
				&& Envelhecimento.ChanceDeMorrerDeVelhice("Human", 0) == 0 && Envelhecimento.ChanceDeMorrerDeVelhice("Saiyan", 0) == 0
				&& Math.Abs(Envelhecimento.ChanceDeMorrerDeVelhice("Human", 75) - 0.10) < 1e-9 && Envelhecimento.ChanceDeMorrerDeVelhice("Human", 1000) >= 1);
			// UM CORPO SOLTO de idade dada, com a hora cheia no relogio da velhice (3.600.000 ms), passa UMA vez pelo sorteio de producao com o
			// dado da bancada no zero (contado: "nao sorteou" se prova pelo dado nao consultado). Fora do mundo: nao entra no `_players`, e a
			// zona e um interior vazio so dele, que sai do mapa de zonas no fim.
			(bool Vivo, bool Marcado, long Ms, int Consultas) SortearUmCorpoFl(int idade)
			{
				ZoneKey zona = ZoneKey.Interior("bancada_filhos_velhice", (ulong)(1000 + idade));
				var corpo = new ServerPlayer
				{
					Id = _nextId++, Name = $"Sorteado de {idade}", Race = "Human", Genero = "Male", Idade = idade, Zone = zona, Conta = "",
					Ficha = new Jandirus.Core.Stats.Fighter { Name = $"Sorteado de {idade}", Race = "Human", BP = 1000, Idade = idade },
					Livro = new Jandirus.Core.Skills.SkillBook(), MsDeVelhice = 3_600_000,
				};
				PrepararCombate(corpo, null);
				int consultas = 0;
				Func<double>? dadoDeAntes = DadoDaVelhiceDeTeste;
				DadoDaVelhiceDeTeste = () => { consultas++; return 0.0; };
				try { SortearAVelhice(corpo); }
				finally
				{
					DadoDaVelhiceDeTeste = dadoDeAntes;
					if (ZoneList(zona.Hash).Count == 0) _zones.Remove(zona.Hash);
				}
				return (!corpo.Ficha.dead, corpo.Ficha.aged_out, corpo.MsDeVelhice, consultas);
			}
			var bebeNoSorteio = SortearUmCorpoFl(0);
			var velhoNoSorteio = SortearUmCorpoFl(80);
			AfirmarFl("...e o SORTEIO DE HORA EM HORA nao o consulta: com a hora cheia e o dado no zero, o de zero anos sai vivo, sem consulta e com o "
					+ "relogio zerado -- e o de 80, no mesmo sorteio, e consultado uma vez e morre de velhice (`aged_out`)",
				bebeNoSorteio is { Vivo: true, Marcado: false, Ms: 0, Consultas: 0 } && velhoNoSorteio is { Vivo: false, Marcado: true, Consultas: 1 },
				$"bebe {bebeNoSorteio}, velho {velhoNoSorteio}");
			var semZero = new CharacterDraft { Name = "Bebe", Race = "Human", Age = 0, Backstory = "uma historia de bebe" };
			var comZero = new CharacterDraft { Name = "Bebe", Race = "Human", Age = 0, Backstory = "uma historia de bebe", FilhoDe = 1 };
			AfirmarFl("a ficha so aceita zero anos de quem nasce de um bebe (`CharacterDraft.FilhoDe`)",
				semZero.Validar().Contains("idade") && comZero.Validar().Length == 0, $"'{semZero.Validar()}' / '{comZero.Validar()}'");

			// ============================================================ B) O PEDIDO
			GD.Print("[filhos] -- B) o pedido: o amor correspondido, o verb, o cartao e o sim --");
			ServerPlayer? goku = Entrar(0, Ficha("Goku", "Saiyan", "Male", "Saiyan"));
			ServerPlayer? chichi = Entrar(1, Ficha("Chichi", "Human", "Female"));
			ServerPlayer? bulma = Entrar(2, Ficha("Bulma", "Human", "Female"));
			AfirmarFl("(montagem) Goku (Saiyajin), Chichi e Bulma (Humanas) entram pela porta e sao JOGADORES",
				goku != null && chichi != null && bulma != null && EhJogador(goku) && EhJogador(chichi) && EhJogador(bulma),
				$"{c[0].Recusa} | {c[1].Recusa} | {c[2].Recusa}");
			if (goku == null || chichi == null || bulma == null) return;
			// A HERANCA TEM DE APARECER CONTRA A SEMENTE: o pai bem forte (o quarto dele bate no teto) e a mae de 24.000.
			goku.Ficha.BP = 400_000;
			chichi.Ficha.BP = 24_000;
			LadoALado(chichi, goku);

			List<string> semAmor = Ouvir(() => UsarHabilidade(goku, "filho_pedir"));
			AfirmarFl("SEM AMOR NAO HA PEDIDO: o verb nao aparece, e o pedido cru diz o que falta (declarar AMOR na aba People)",
				!VeOVerb(goku, "hab:filho_pedir") && chichi.PedidoDeFilho == null && semAmor.Any(x => x.Contains("declare AMOR")), Ultimos(semAmor));

			Amar(goku, chichi);
			List<string> umLado = Ouvir(() => UsarHabilidade(goku, "filho_pedir"));
			AfirmarFl("AMOR DE UM LADO SO NAO BASTA: Goku declarou, Chichi nao -- o pedido e recusado e o verb segue apagado",
				chichi.PedidoDeFilho == null && !VeOVerb(goku, "hab:filho_pedir") && umLado.Any(x => x.Contains("ainda não declarou amor")), Ultimos(umLado));
			AmorDeUmLadoSoDeTeste = true;
			try { UsarHabilidade(goku, "filho_pedir"); }
			finally { AmorDeUmLadoSoDeTeste = false; }
			AfirmarFl("CONTRA-EXEMPLO (defeito injetado: o amor de um lado so): o mesmo pedido PASSA -- a regra de cima REPROVA", chichi.PedidoDeFilho != null);
			chichi.PedidoDeFilho = null;

			Amar(chichi, goku);
			AfirmarFl("COM O AMOR CORRESPONDIDO o verb 'Ter um filho' acende pros dois (o fato `TemUmAmor`) -- e nao pra Bulma",
				VeOVerb(goku, "hab:filho_pedir") && VeOVerb(chichi, "hab:filho_pedir") && !VeOVerb(bulma, "hab:filho_pedir"));
			List<string> pediu = Ouvir(() => UsarHabilidade(goku, "filho_pedir"));
			var cartoes = new List<PedidoNaTela>();
			PedidosDe(chichi, cartoes);
			AfirmarFl("O PEDIDO vira cartao na tela da Chichi, com o nome de quem pede e o prazo, e acende 'Aceitar o filho' e 'Recusar o filho'",
				chichi.PedidoDeFilho != null && cartoes.Any(p => p.Fato == Fatos.PedidoDeFilho && p.Texto.Contains("Goku") && p.Segundos > 0)
				&& VeOVerb(chichi, "hab:filho_sim") && VeOVerb(chichi, "hab:filho_nao") && !VeOVerb(goku, "hab:filho_sim"), Ultimos(pediu));
			List<string> recusou = Ouvir(() => UsarHabilidade(chichi, "filho_nao"));
			AfirmarFl("o 'nao' tira o pedido da mesa, e bebe nenhum e concebido", chichi.PedidoDeFilho == null && _bebes.Bebes.Count == 0, Ultimos(recusou));

			UsarHabilidade(goku, "filho_pedir");
			List<string> aceitou = Ouvir(() => UsarHabilidade(chichi, "filho_sim"));
			BebeACaminho? bebe = BebeDe(chichi);
			AfirmarFl("O 'SIM' CONCEBE: um bebe a caminho -- Half-Saiyan (Humana com Saiyajin), pai Goku, mae Chichi, as tres linhagens do meio-Saiyajin",
				bebe is { Raca: Filhos.MeioSaiyajin, Pai: "Goku", Mae: "Chichi" } && bebe.SigPai == goku.Assinatura
				&& bebe.Linhagens.SequenceEqual(CharacterDraft.EscolhasDeClasse(Filhos.MeioSaiyajin)), Ultimos(aceitou));
			AfirmarFl("...com a foto do poder: o pai em um quarto com teto (400.000 -> 10.000), a mae inteira (24.000)",
				bebe is { BpDoPai: 10_000, BpDaMae: 24_000 }, $"{bebe?.BpDoPai:N0} / {bebe?.BpDaMae:N0}");
			AfirmarFl("...e a zona fica sabendo da gravidez (`view(9)`, `Mating.dm:198`)", aceitou.Any(x => x.Contains("está grávida")), Ultimos(aceitou));
			if (bebe == null) return;

			// ============================================================ C) AS RECUSAS
			GD.Print("[filhos] -- C) as recusas: mesmo sexo, a mae que ja espera, longe, morto --");
			Amar(chichi, bulma);
			Amar(bulma, chichi);
			LadoALado(bulma, chichi);
			List<string> mesmoSexo = Ouvir(() => UsarHabilidade(chichi, "filho_pedir"));
			AfirmarFl("MESMO SEXO NAO TEM FILHO, com amor correspondido e tudo (`try_have_child`)",
				bulma.PedidoDeFilho == null && mesmoSexo.Any(x => x.Contains("sexos opostos")), Ultimos(mesmoSexo));
			LadoALado(chichi, goku);
			List<string> jaEspera = Ouvir(() => UsarHabilidade(goku, "filho_pedir"));
			AfirmarFl("A MAE QUE JA ESPERA NAO CONCEBE OUTRO (o `Pregnant` do DM): um bebe por vez",
				chichi.PedidoDeFilho == null && jaEspera.Any(x => x.Contains("já espera um bebê")), Ultimos(jaEspera));
			Vec2 dela = chichi.Pos;
			goku.Pos = dela + new Vec2(12 * T, 0);
			string longe = PorQueNaoTemFilho(goku, chichi);
			goku.Pos = dela + new Vec2(T, 0);
			goku.Ficha.dead = true;
			string morto = PorQueNaoTemFilho(goku, chichi);
			goku.Ficha.dead = false;
			AfirmarFl("LONGE NAO, E MORTO NAO (`mate_pair_ok`: a regra e da morte, e nao de luta)",
				longe.Contains("do seu lado") && morto.Contains("mortos"), $"'{longe}' / '{morto}'");

			// ============================================================ D) A OFERTA
			GD.Print("[filhos] -- D) a oferta: o bebe no fim da lista de slots --");
			bool logou = mesa.Entra(c[3]) && mesa.Loga(c[3], ContasDaBancadaDosFilhos[3]);
			AfirmarFl("A OFERTA VIAJA: a conta nova recebe, no fim do `S2C.SlotList`, o bebe de Goku e Chichi -- id, pais, raca e as tres linhagens",
				logou && c[3].Bebe is { } oferta && oferta.Id == bebe.Id && oferta.Pai == "Goku" && oferta.Mae == "Chichi"
				&& oferta.Raca == Filhos.MeioSaiyajin && oferta.Linhagens.Length == 3,
				c[3].Bebe is { } o ? $"#{o.Id} {o.Pai} e {o.Mae}, {o.Raca}, {string.Join("/", o.Linhagens)}" : "sem oferta");

			// ============================================================ E) O PARTO
			GD.Print("[filhos] -- E) o parto: o CreateChar de quem aceitou nascer do bebe --");
			CharacterDraft doGohan = Ficha("Gohan", "Human", "Male", "Future Lineage");   // a raca e a idade da ficha NAO valem
			doGohan.FilhoDe = bebe.Id;
			c[3].CriarPersonagem(0, doGohan);
			bool nasceu = mesa.Bombeia(() => c[3].NoMundo || c[3].Recusa != null, 8000) && c[3].NoMundo;
			ServerPlayer? gohan = mesa.CorpoDe(ContasDaBancadaDosFilhos[3]);
			AfirmarFl("O PARTO PELA PORTA: nasce Half-Saiyan com ZERO anos (a ficha dizia Humano de 18) -- e vivo: a velhice nao o leva no login",
				nasceu && gohan != null && gohan.Ficha.Race == Filhos.MeioSaiyajin && gohan.Idade == 0 && gohan.Ficha.Idade == 0
				&& !gohan.Ficha.dead && !gohan.Ficha.aged_out, $"{c[3].Recusa} | {gohan?.Ficha.Race} de {gohan?.Idade}");
			AfirmarFl("...com a linhagem que escolheu entre as tres do meio-Saiyajin (Future Lineage) -- e ela e a classe dele",
				gohan?.Ficha.Class == "Future Lineage" && gohan.Linhagem == "Future Lineage", $"{gohan?.Ficha.Class} / {gohan?.Linhagem}");
			AfirmarFl("...DO LADO DA MAE (`SpawnPoints.dm:137`): na zona dela, colado nela",
				gohan != null && gohan.Zone.Hash == chichi.Zone.Hash && Vec2.Distance(gohan.Pos, chichi.Pos) <= 2 * T,
				gohan != null ? $"{Vec2.Distance(gohan.Pos, chichi.Pos) / T:0.#} tiles" : "");
			double minimo = (bebe.BpDoPai + bebe.BpDaMae) / 24;
			AfirmarFl("...COM O PODER DOS PAIS: o BP passa de 1/24 de cada um -- e o potencial escondido NAO herda mais os dois (2026-10-26, o dono: \"os filhos q antes herdavam o bp dos dois pais como hidden n vao ter mais isso\")",
				gohan != null && gohan.Ficha.BP >= minimo - 2 && gohan.Ficha.hiddenpotential < bebe.BpDoPai + bebe.BpDaMae,
				$"BP {gohan?.Ficha.BP:N0} (minimo {minimo:N0}), potencial {gohan?.Ficha.hiddenpotential:N0}");
			AfirmarFl("...e o bebe saiu da fila", BebeDe(chichi) == null && OfertaDaCriacao == null);

			bool logou2 = mesa.Entra(c[4]) && mesa.Loga(c[4], ContasDaBancadaDosFilhos[4]);
			CharacterDraft doAtrasado = Ficha("Goten", "Human", "Male");
			doAtrasado.FilhoDe = bebe.Id;
			c[4].CriarPersonagem(0, doAtrasado);
			mesa.Bombeia(() => c[4].NoMundo || c[4].Recusa != null, 4000);
			AfirmarFl("QUEM CHEGA DEPOIS NAO NASCE DO MESMO BEBE: a ficha e recusada ('ja nasceu') e nenhum corpo entra",
				logou2 && !c[4].NoMundo && c[4].Recusa?.Contains("já nasceu") == true && mesa.CorpoDe(ContasDaBancadaDosFilhos[4]) == null,
				c[4].Recusa ?? "sem recusa");

			// ============================================================ F) DOIS SAIYAJINS, O MODO ALEATORIO E O CONTRA-EXEMPLO
			GD.Print("[filhos] -- F) dois Saiyajins de linhagens diferentes, o modo de racas aleatorias e o filho sem heranca --");
			ServerPlayer? vegeta = Entrar(5, Ficha("Vegeta", "Saiyan", "Male", "Saiyan"));
			ServerPlayer? gine = Entrar(6, Ficha("Gine", "Saiyan", "Female", "Primal Saiyan"));
			AfirmarFl("(montagem) Vegeta (Saiyan) e Gine (Primal Saiyan) entram pela porta", vegeta != null && gine != null, $"{c[5].Recusa} | {c[6].Recusa}");
			if (vegeta == null || gine == null) return;
			// AS CLASSES CRAVADAS: o sorteio da criacao e o do DM, e a regua aqui e "a mais rara".
			vegeta.Ficha.Class = "Elite";
			vegeta.Ficha.SaiyanLineage = "Saiyan";
			gine.Ficha.Class = "Normal Primal Saiyan";
			gine.Ficha.SaiyanLineage = "Primal Saiyan";
			vegeta.Ficha.BP = 40_000;
			gine.Ficha.BP = 8_000;
			Amar(vegeta, gine);
			Amar(gine, vegeta);
			LadoALado(gine, vegeta);
			UsarHabilidade(vegeta, "filho_pedir");
			UsarHabilidade(gine, "filho_sim");
			BebeACaminho? saiyajin = BebeDe(gine);
			AfirmarFl("DOIS SAIYAJINS DE LINHAGENS DIFERENTES: o bebe e Saiyajin e oferece as DUAS linhagens -- o filho escolhe",
				saiyajin is { Raca: "Saiyan" } && saiyajin.Linhagens.SequenceEqual(["Saiyan", "Primal Saiyan"]),
				saiyajin != null ? string.Join("/", saiyajin.Linhagens) : "sem bebe");
			if (saiyajin == null) return;

			EscolherModoDeRacas(ModoDeRacas.Aleatorio, "bancada dos filhos");
			bool logou3 = mesa.Entra(c[7]) && mesa.Loga(c[7], ContasDaBancadaDosFilhos[7]);
			string sorteadaNaVaga = c[7].Slots is { Count: > 0 } vagas ? vagas[0].RacaSorteada ?? "" : "";
			CharacterDraft doTarble = Ficha("Tarble", "Human", "Male", "Saiyan");
			doTarble.FilhoDe = saiyajin.Id;
			c[7].CriarPersonagem(0, doTarble);
			mesa.Bombeia(() => c[7].NoMundo || c[7].Recusa != null, 8000);
			ServerPlayer? tarble = mesa.CorpoDe(ContasDaBancadaDosFilhos[7]);
			AfirmarFl("NO MODO DE RACAS ALEATORIAS o filho nasce da raca dos pais -- o sorteio da vaga nao vale pra ele (o dono: *\"mesmo q seja no modo de raça random\"*)",
				logou3 && sorteadaNaVaga.Length > 0 && tarble?.Ficha.Race == "Saiyan", $"a vaga sorteou '{sorteadaNaVaga}'; nasceu {tarble?.Ficha.Race}");
			AfirmarFl("A CLASSE MAIS RARA DOS PAIS na linhagem escolhida: Elite (o pai) contra a Primal comum da mae (que na linhagem Saiyan vira Normal) = Elite",
				tarble?.Ficha.Class == "Elite" && tarble.Ficha.SaiyanLineage == "Saiyan", $"{tarble?.Ficha.Class} / {tarble?.Ficha.SaiyanLineage}");

			UsarHabilidade(vegeta, "filho_pedir");
			UsarHabilidade(gine, "filho_sim");   // a mae ja pariu: pode conceber de novo
			BebeACaminho? segundo = BebeDe(gine);
			bool logou4 = segundo != null && mesa.Entra(c[8]) && mesa.Loga(c[8], ContasDaBancadaDosFilhos[8]);
			ServerPlayer? semHeranca = null;
			if (segundo != null)
			{
				CharacterDraft doCru = Ficha("Cru", "Human", "Male", "Primal Saiyan");
				doCru.FilhoDe = segundo.Id;
				FilhoSemHerancaDeTeste = true;
				try
				{
					c[8].CriarPersonagem(0, doCru);
					mesa.Bombeia(() => c[8].NoMundo || c[8].Recusa != null, 8000);
				}
				finally { FilhoSemHerancaDeTeste = false; }
				semHeranca = mesa.CorpoDe(ContasDaBancadaDosFilhos[8]);
			}
			AfirmarFl("CONTRA-EXEMPLO (defeito injetado: o filho sem heranca): nasce sem o BP dos pais (abaixo de 1/24 dos 18.000) -- a regua do parto REPROVA",
				logou4 && semHeranca != null && segundo != null && semHeranca.Ficha.BP < (segundo.BpDoPai + segundo.BpDaMae) / 24 - 2,
				$"BP {semHeranca?.Ficha.BP:N0}");
			EscolherModoDeRacas(modoAntes, "bancada dos filhos (volta)");

			// ============================================================ G) A RESPOSTA DO DONO: O OVO, O MEIO-SAIYAJIN E O ANDROIDE
			GD.Print("[filhos] -- G) a resposta do dono: as racas de ovo tem filho sozinhas, o meio-Saiyajin tem filho, o androide de energia infinita e humano --");
			AfirmarFl("O SANGUE: meio-Saiyajin com Humano, com Saiyajin ou com outro meio-Saiyajin da meio-Saiyajin; o androide conta como Humano -- com Saiyajin da meio-Saiyajin, com Humano (ou outro androide) da Humano; com o resto nao cruza",
				Filhos.RacaDoFilho(Filhos.MeioSaiyajin, "Human") == Filhos.MeioSaiyajin && Filhos.RacaDoFilho("Human", Filhos.MeioSaiyajin) == Filhos.MeioSaiyajin
				&& Filhos.RacaDoFilho(Filhos.MeioSaiyajin, "Saiyan") == Filhos.MeioSaiyajin && Filhos.RacaDoFilho(Filhos.MeioSaiyajin, Filhos.MeioSaiyajin) == Filhos.MeioSaiyajin
				&& Filhos.RacaDoFilho("Saiyan", "Android") == Filhos.MeioSaiyajin && Filhos.RacaDoFilho("Android", "Human") == "Human"
				&& Filhos.RacaDoFilho("Android", "Android") == "Human" && Filhos.RacaDoFilho("Android", "Majin") == "");
			// (2026-12-09, o pedido 355) A IDADE PRA GERAR VIROU 18 PRA TODA RACA -- era a regra do DM (16, ou o auge: o Saibaman aos 10).
			AfirmarFl("(o pedido 355) G. A IDADE PRA GERAR: 18 anos pra TODA raca (o dono: *\"NAO permita q personagens abaixo de 18 possam ter "
					+ "filhos\"*) -- o Humano, o Saibaman (auge 10), o Majin (que nao envelhece), o Namekuseijin e o Frost Demon",
				Filhos.IdadeMinimaParaFilhos == 18 && Filhos.IdadeParaGerar("Human") == 18 && Filhos.IdadeParaGerar("Saibaman") == 18
				&& Filhos.IdadeParaGerar("Majin") == 18 && Filhos.IdadeParaGerar("Namekian") == 18 && Filhos.IdadeParaGerar("Frost Demon") == 18,
				$"{Filhos.IdadeParaGerar("Human")} | {Filhos.IdadeParaGerar("Saibaman")} | {Filhos.IdadeParaGerar("Majin")} | {Filhos.IdadeParaGerar("Namekian")}");

			ServerPlayer? piccolo = Entrar(9, Ficha("Piccolo", "Namekian", "Male", "Warrior clan"));
			ServerPlayer? videl = Entrar(11, Ficha("Videl", "Human", "Female"));
			ServerPlayer? lapis = Entrar(12, Ficha("Lapis", "Human", "Male"));
			AfirmarFl("(montagem) Piccolo (Namekuseijin), Videl (Humana) e Lapis (Humano, que vai virar androide) entram pela porta",
				piccolo != null && videl != null && lapis != null, $"{c[9].Recusa} | {c[11].Recusa} | {c[12].Recusa}");
			if (piccolo == null || videl == null || lapis == null || gohan == null) return;

			// ---- o ovo: o Piccolo, sozinho ----
			piccolo.Ficha.BP = 400_000;
			piccolo.Ficha.Class = "Warrior clan";
			piccolo.Idade = 17;   // (2026-12-09, o pedido 355) um ano antes dos 18 -- era 5, contra os 16 de antes
			List<string> novo = Ouvir(() => UsarHabilidade(piccolo, "filho_ovo"));
			AfirmarFl("JOVEM DEMAIS NAO POE OVO (o pedido 355): o Namekuseijin de 17 anos nao ve 'Pôr um ovo', e o aperto cru diz a idade (18)",
				!VeOVerb(piccolo, "hab:filho_ovo") && BebeDe(piccolo) == null && novo.Any(x => x.Contains("jovem demais para pôr um ovo (18 anos)")),
				Ultimos(novo));
			piccolo.Idade = 18;
			List<string> antesDoDono;
			Filhos.FilhosComoAntesDeTeste = true;
			try { antesDoDono = Ouvir(() => UsarHabilidade(piccolo, "filho_ovo")); }
			finally { Filhos.FilhosComoAntesDeTeste = false; }
			AfirmarFl("CONTRA-EXEMPLO (defeito injetado: as regras de antes da resposta, ovo nenhum): o mesmo aperto NAO poe o ovo -- a prova de baixo REPROVA",
				BebeDe(piccolo) == null && antesDoDono.Any(x => x.Contains("não põe ovo")), Ultimos(antesDoDono));
			List<string> semCorpo;
			Filhos.OvoSemCorpoDeTeste = true;
			try { semCorpo = Ouvir(() => UsarHabilidade(piccolo, "filho_ovo")); }
			finally { Filhos.OvoSemCorpoDeTeste = false; }
			BebeACaminho? ovoSemCorpo = BebeDe(piccolo);
			AfirmarFl("CONTRA-EXEMPLO (defeito injetado: o ovo de antes, guardado como a gravidez): o ovo entra na fila e NENHUMA obra cai no chao -- a prova do ovo no chao REPROVA",
				ovoSemCorpo is { DeOvo: true, Ovo: 0 } && !_noChao.Any(o => o.Tipo == Filhos.TipoDoOvo), Ultimos(semCorpo));
			if (ovoSemCorpo != null) TirarOBebeDaFila(ovoSemCorpo);   // o ovo de mentira sai da fila
			List<string> pos = Ouvir(() => UsarHabilidade(piccolo, "filho_ovo"));
			BebeACaminho? ovo = BebeDe(piccolo);
			AfirmarFl("AS RACAS DE OVO TEM FILHO SOZINHAS (o dono): o Namekuseijin adulto ve 'Pôr um ovo' -- e o Humano nao --, e o aperto poe o ovo: Namekuseijin, o cla dele (Warrior clan) como a unica linhagem, quem o pos no lugar da mae e o pai vazio",
				VeOVerb(piccolo, "hab:filho_ovo") && !VeOVerb(videl, "hab:filho_ovo") && ovo is { DeOvo: true, Raca: "Namekian", Mae: "Piccolo", Pai: "" }
				&& ovo.Linhagens.SequenceEqual(["Warrior clan"]) && pos.Any(x => x.Contains("põe um ovo")), Ultimos(pos));
			AfirmarFl("...com a heranca do `Lay_Egg`: um quarto do BP, SEM o teto do pai (400.000 -> 100.000)",
				ovo is { BpDaMae: 100_000, BpDoPai: 0 }, $"{ovo?.BpDaMae:N0} / {ovo?.BpDoPai:N0}");
			List<string> outroOvo = Ouvir(() => UsarHabilidade(piccolo, "filho_ovo"));
			List<string> humano = Ouvir(() => UsarHabilidade(videl, "filho_ovo"));
			AfirmarFl("UM OVO POR VEZ, e o Humano nao poe ovo (a raca dele tem filho com um par)",
				_bebes.Bebes.Count(b => b.SigMae == piccolo.Assinatura) == 1 && outroOvo.Any(x => x.Contains("já tem um ovo"))
				&& humano.Any(x => x.Contains("não põe ovo")), $"{Ultimos(outroOvo)} || {Ultimos(humano)}");
			if (ovo == null) return;

			// ---- O OVO NO CHAO (o dono, 2026-10-17: *"tinha um sprite de ovo"*) ----
			Obra? casca = OvoNoChao(ovo);
			(int ovoX, int ovoY) = casca != null ? Jandirus.Core.Tech.CatalogoDeObras.Celula(casca.X, casca.Y) : (-99, -99);
			(int picX, int picY) = Jandirus.Core.Tech.CatalogoDeObras.Celula(piccolo.Pos.X, piccolo.Pos.Y);
			bool noMundoJson = casca != null && System.IO.File.Exists(CaminhoDoMundo)
				&& System.IO.File.ReadAllText(CaminhoDoMundo).Contains($"\"Id\": {casca.Id},");
			AfirmarFl("O OVO FICA NO CHAO (o dono: *\"tinha um sprite de ovo\"*): a obra 'Egg' numa celula do lado do Piccolo, ligada ao ovo da fila, com a arte do `Egg.dmi` do DM -- e ela vai pro `mundo.json`",
				casca != null && casca.Zona.Equals(piccolo.Zone) && Math.Max(Math.Abs(ovoX - picX), Math.Abs(ovoY - picY)) == 1
				&& _obras?.Get(Filhos.TipoDoOvo)?.Arte == "res://Assets/Sprites/Misc/Egg.tres" && noMundoJson,
				casca != null ? $"obra #{casca.Id} em ({ovoX},{ovoY}), Piccolo em ({picX},{picY}), arte {_obras?.Get(Filhos.TipoDoOvo)?.Arte}, mundo.json {noMundoJson}" : "sem ovo no chao");

			bool logou5 = mesa.Entra(c[10]) && mesa.Loga(c[10], ContasDaBancadaDosFilhos[10]);
			AfirmarFl("A OFERTA DO OVO VIAJA: a conta nova recebe o ovo do Piccolo -- marcado como ovo, sem pai, com o cla",
				logou5 && c[10].Bebe is { DeOvo: true, Mae: "Piccolo", Pai: "" } ofOvo && ofOvo.Id == ovo.Id && ofOvo.Linhagens.SequenceEqual(["Warrior clan"]),
				c[10].Bebe is { } o2 ? $"#{o2.Id} ovo={o2.DeOvo} {o2.Mae}, {o2.Raca}, {string.Join("/", o2.Linhagens)}" : "sem oferta");
			CharacterDraft doDende = Ficha("Dende", "Human", "Male", "Dragon clan");   // a raca e o cla da ficha NAO valem: valem os do ovo
			doDende.FilhoDe = ovo.Id;
			// QUEM POS SE AFASTA ANTES DO PARTO: o filho tem de nascer do lado do OVO, e nao do lado do Piccolo.
			Vec2 ondeOOvoEsta = casca != null ? new Vec2(casca.X, casca.Y) : piccolo.Pos;
			piccolo.Pos += new Vec2(12 * T, 0);
			c[10].CriarPersonagem(0, doDende);
			bool chocou = mesa.Bombeia(() => c[10].NoMundo || c[10].Recusa != null, 8000) && c[10].NoMundo;
			ServerPlayer? dende = mesa.CorpoDe(ContasDaBancadaDosFilhos[10]);
			AfirmarFl("O OVO CHOCA PELA PORTA: nasce Namekuseijin de ZERO anos com o cla de quem o pos (Warrior clan, e nao o Dragon clan da ficha), do lado do OVO -- e nao do Piccolo, que se afastou -- e o ovo some do chao",
				chocou && dende is { Race: "Namekian", Idade: 0 } && dende.Ficha.Class == "Warrior clan"
				&& dende.Zone.Hash == piccolo.Zone.Hash && Vec2.Distance(dende.Pos, ondeOOvoEsta) <= 1.5f * T && Vec2.Distance(dende.Pos, piccolo.Pos) > 6 * T
				&& (casca == null || !_noChao.Contains(casca)),
				$"{c[10].Recusa} | {dende?.Race} {dende?.Ficha.Class} de {dende?.Idade}, a {(dende != null ? Vec2.Distance(dende.Pos, ondeOOvoEsta) / T : -1):0.0} tile(s) do ovo");
			piccolo.Pos -= new Vec2(12 * T, 0);
			// (2026-12-02, o pedido 281) A IDADE ANDA PELO RELOGIO DA IDADE (1 ano a cada 6 h desde a criacao): o carimbo do filho e o instante
			// do parto nesse relogio -- a um minuto, no maximo, de agora -- e nao o zero de um save antigo nem um mes do calendario.
			long agoraNaIdade = RelogioDaIdadeMs();
			AfirmarFl("A IDADE DO FILHO CONTA A PARTIR DO PARTO (2026-12-02, o pedido 281: o relogio da idade): o carimbo dele e o instante do "
					+ "parto, e os meses sao zero",
				dende is { MesesDaIdade: 0 } && Math.Abs(agoraNaIdade - dende.IdadeContadaAteMs) <= 60_000,
				$"contada ate {dende?.IdadeContadaAteMs}, relogio da idade agora {agoraNaIdade}");
			AfirmarFl("...com o poder do ovo: o BP passa de 1/24 do quarto (100.000) -- o potencial escondido nao o herda mais (2026-10-26) -- e o ovo sai da fila",
				dende != null && dende.Ficha.BP >= 100_000 / 24 - 2 && dende.Ficha.hiddenpotential < 100_000 && BebeDe(piccolo) == null,
				$"BP {dende?.Ficha.BP:N0}, potencial {dende?.Ficha.hiddenpotential:N0}");

			// ---- O OVO QUEBRA: um soco no ovo, e o filho que ia nascer dele se perde ----
			List<string> doSegundoOvo = Ouvir(() => UsarHabilidade(piccolo, "filho_ovo"));
			BebeACaminho? ovo2 = BebeDe(piccolo);
			Obra? casca2 = ovo2 != null ? OvoNoChao(ovo2) : null;
			List<string> soco = casca2 != null ? Ouvir(() => Estragar(casca2, 1e9, videl)) : [];
			AfirmarFl("O OVO QUEBRA NUM SOCO (o `mob/Egg` era atacavel e caia num golpe): a obra sai do chao, o ovo sai da fila, e quem o pos ouve que o filho se perdeu",
				casca2 != null && !_noChao.Contains(casca2) && BebeDe(piccolo) == null && soco.Any(x => x.Contains("o seu ovo foi quebrado")),
				$"{Ultimos(doSegundoOvo)} || {Ultimos(soco)}");

			// ---- o meio-Saiyajin: o Gohan cresce e tem filho com a Videl ----
			Amar(gohan, videl);
			Amar(videl, gohan);
			LadoALado(videl, gohan);
			List<string> menino = Ouvir(() => UsarHabilidade(gohan, "filho_pedir"));
			AfirmarFl("O RECEM-NASCIDO AINDA NAO TEM FILHO: o Gohan de 0 anos, com o amor correspondido, ouve que e jovem demais",
				videl.PedidoDeFilho == null && menino.Any(x => x.Contains("jovem demais")), Ultimos(menino));
			gohan.Idade = 18;   // ele cresceu (a Sala do Tempo e o calendario deste port)
			gohan.Ficha.Idade = 18;
			List<string> esteril;
			Filhos.FilhosComoAntesDeTeste = true;
			try { esteril = Ouvir(() => UsarHabilidade(gohan, "filho_pedir")); }
			finally { Filhos.FilhosComoAntesDeTeste = false; }
			AfirmarFl("CONTRA-EXEMPLO (defeito injetado: o meio-Saiyajin esteril do DM): o pedido e recusado -- a prova de baixo REPROVA",
				videl.PedidoDeFilho == null && esteril.Any(x => x.Contains("não gera filhos")), Ultimos(esteril));
			UsarHabilidade(gohan, "filho_pedir");
			List<string> simDaVidel = Ouvir(() => UsarHabilidade(videl, "filho_sim"));
			BebeACaminho? pan = BebeDe(videl);
			AfirmarFl("O MEIO-SAIYAJIN TEM FILHO (o dono): o Gohan crescido com a Videl (Humana) concebe outro meio-Saiyajin -- que escolhe entre as tres linhagens",
				pan is { Raca: Filhos.MeioSaiyajin, Pai: "Gohan", Mae: "Videl", DeOvo: false }
				&& pan.Linhagens.SequenceEqual(CharacterDraft.EscolhasDeClasse(Filhos.MeioSaiyajin)), Ultimos(simDaVidel));

			// ---- o androide: o de absorcao nao tem filho; o de energia infinita e humano pro genoma ----
			if (gine == null) return;
			lapis.Race = "Android";   // o que o `VirarAndroide` de producao escreve
			lapis.Ficha.AndroideAbsorcao = true;
			lapis.Ficha.AndroideInfinito = false;
			Amar(lapis, gine);
			Amar(gine, lapis);
			LadoALado(gine, lapis);
			List<string> absorcao = Ouvir(() => UsarHabilidade(lapis, "filho_pedir"));
			AfirmarFl("O ANDROIDE DE ABSORCAO NAO TEM FILHO: o pedido dele e recusado",
				gine.PedidoDeFilho == null && absorcao.Any(x => x.Contains("absorção não gera")), Ultimos(absorcao));
			lapis.Ficha.AndroideAbsorcao = false;
			lapis.Ficha.AndroideInfinito = true;
			List<string> semFilho;
			Filhos.FilhosComoAntesDeTeste = true;
			try { semFilho = Ouvir(() => UsarHabilidade(lapis, "filho_pedir")); }
			finally { Filhos.FilhosComoAntesDeTeste = false; }
			AfirmarFl("CONTRA-EXEMPLO (defeito injetado: o androide sem filho do DM): o de energia infinita tambem e recusado -- a prova de baixo REPROVA",
				gine.PedidoDeFilho == null && semFilho.Any(x => x.Contains("não gera filhos")), Ultimos(semFilho));
			UsarHabilidade(lapis, "filho_pedir");
			List<string> simDaGine = Ouvir(() => UsarHabilidade(gine, "filho_sim"));
			BebeACaminho? doAndroide = BebeDe(gine);
			AfirmarFl("O ANDROIDE DE ENERGIA INFINITA E HUMANO PRO GENOMA (o dono: *\"saiyajin + androide de energia infinita = meio saiyajin\"*): com a Gine (Saiyajin) concebe um meio-Saiyajin",
				doAndroide is { Raca: Filhos.MeioSaiyajin, Pai: "Lapis", RacaDoPai: "Android" }, Ultimos(simDaGine));

			// ============================================================ H) O DISCO
			GD.Print("[filhos] -- H) o disco: o bebe a caminho volta igual do bebes.json --");
			LadoALado(chichi, goku);
			UsarHabilidade(goku, "filho_pedir");
			UsarHabilidade(chichi, "filho_sim");   // o Gohan ja nasceu: a Chichi pode de novo
			BebeACaminho? antes = BebeDe(chichi);
			int proximoAntes = _bebes.Proximo;
			_bebes = new BebesNoDisco();   // a memoria some...
			CarregarBebes();               // ...e volta do arquivo
			BebeACaminho? lido = BebeDe(chichi);
			AfirmarFl("O DISCO: o bebe a caminho volta do `bebes.json` igual -- pais, raca, linhagens e a foto do poder -- e o proximo numero tambem",
				antes != null && lido != null && lido.Id == antes.Id && lido.Pai == antes.Pai && lido.Raca == antes.Raca
				&& lido.Linhagens.SequenceEqual(antes.Linhagens) && lido.BpDoPai == antes.BpDoPai && lido.BpDaMae == antes.BpDaMae
				&& _bebes.Proximo == proximoAntes, lido != null ? $"#{lido.Id} {lido.Pai} e {lido.Mae}" : "nada voltou");

			// ============================================================ I) O BEBE (2026-10-18)
			GD.Print("[filhos] -- I) o bebe: o filho de sangue Humano ou Saiyajin anda como bebe na primeira hora de jogo --");
			// O PACOTE DE APARENCIA LIDO COMO O CLIENTE O LE (`GameClient`, no `case S2C.PeerLook`) ate o segundo byte de marcas -- o bit 0
			// e o bebe. `Sobra` sao os bytes que ficaram sem leitor.
			(bool Bebe, int Sobra) MarcaDoBebe(ServerPlayer p)
			{
				var fio = new LiteNetLib.Utils.NetDataReader(PacoteDeAparencia(p).CopyData());
				fio.GetByte();
				fio.GetInt(); fio.GetString(Protocol.MaxNomeNoFio); fio.GetString(24); fio.GetString(8);
				fio.GetAppearance();
				fio.GetByte(); fio.GetByte(); fio.GetString(120);
				return ((fio.GetByte() & 1) != 0, fio.AvailableBytes);
			}

			AfirmarFl("QUEM NASCE BEBE (o dono: *\"Saiyajins, meio saiyajins, e humanos filhos de players\"*): o Humano, o Saiyajin e o meio-Saiyajin; o Namekuseijin e o Majin nao",
				Filhos.NasceBebe("Human") && Filhos.NasceBebe("Saiyan") && Filhos.NasceBebe(Filhos.MeioSaiyajin)
				&& !Filhos.NasceBebe("Namekian") && !Filhos.NasceBebe("Majin"));
			AfirmarFl("O PARTO NASCE BEBE: o Gohan (meio-Saiyajin) e o Tarble (Saiyajin) estao no mundo com a hora cheia (3.600 s de jogo), e o pacote de aparencia leva a marca sem sobrar byte",
				gohan.BebeRestanteS == Filhos.SegundosDeBebe && tarble?.BebeRestanteS == Filhos.SegundosDeBebe
				&& MarcaDoBebe(gohan) is { Bebe: true, Sobra: 0 } && tarble != null && MarcaDoBebe(tarble).Bebe,
				$"Gohan {gohan.BebeRestanteS:0} s, Tarble {tarble?.BebeRestanteS:0} s");
			AfirmarFl("...e QUEM NAO NASCE BEBE: o Dende (Namekuseijin, do ovo) e o Goku (criado na tela, sem pais) nao tem hora nenhuma, e o pacote deles vai sem a marca",
				dende is { BebeRestanteS: 0 } && goku.BebeRestanteS == 0 && !MarcaDoBebe(dende).Bebe && MarcaDoBebe(goku) is { Bebe: false, Sobra: 0 },
				$"Dende {dende?.BebeRestanteS:0} s, Goku {goku.BebeRestanteS:0} s");

			var aparenciaDeBebe = new Jandirus.Core.Appearance.Appearance { Bebe = true, Cabelo = "Goku" };
			string? folhaDoMenino = _visual?.CorpoSprite(aparenciaDeBebe, "Saiyan", "Male");
			string? folhaDaMenina = _visual?.CorpoSprite(aparenciaDeBebe, "Human", "Female");
			string? folhaCrescida = _visual?.CorpoSprite(new Jandirus.Core.Appearance.Appearance { Cabelo = "Goku" }, "Saiyan", "Male");
			AfirmarFl("A FOLHA DO BEBE (o dono: *\"Baby boy se o personagem for homem e baby girls se for mulher\"*): o menino veste a `Baby Boy`, a menina a `Baby Girl` -- as duas existem no disco --, e sem a marca o mesmo corpo volta a folha da criacao",
				folhaDoMenino == Jandirus.Core.Appearance.VisualCatalog.CorpoDeBebeM && folhaDaMenina == Jandirus.Core.Appearance.VisualCatalog.CorpoDeBebeF
				&& ResourceLoader.Exists(Jandirus.Core.Appearance.VisualCatalog.CorpoDeBebeM) && ResourceLoader.Exists(Jandirus.Core.Appearance.VisualCatalog.CorpoDeBebeF)
				&& folhaCrescida is { Length: > 0 } && folhaCrescida != folhaDoMenino,
				$"{folhaDoMenino} | {folhaDaMenina} | {folhaCrescida}");

			bool semMarca;
			BebeSemMarcaNoPacoteDeTeste = true;
			try { semMarca = !MarcaDoBebe(gohan).Bebe; }
			finally { BebeSemMarcaNoPacoteDeTeste = false; }
			AfirmarFl("CONTRA-EXEMPLO (defeito injetado: o pacote sem a marca do bebe): o Gohan vai pro mundo sem ela -- a regua do pacote REPROVA", semMarca);

			// ---- o relogio anda com ele no mundo ----
			double antesDoTique = gohan.BebeRestanteS;
			TickDosBebes(10);
			double depoisDoTique = gohan.BebeRestanteS;
			AfirmarFl("O RELOGIO ANDA COM ELE NO MUNDO: dez segundos de tique descontam dez segundos de bebe",
				depoisDoTique == antesDoTique - 10, $"{antesDoTique:0} -> {depoisDoTique:0}");
			BebeNaoCresceDeTeste = true;
			try { TickDosBebes(10); }
			finally { BebeNaoCresceDeTeste = false; }
			AfirmarFl("CONTRA-EXEMPLO (defeito injetado: o relogio parado): o mesmo tique nao desconta nada -- a regua do relogio REPROVA",
				gohan.BebeRestanteS == depoisDoTique, $"{gohan.BebeRestanteS:0}");

			// ---- deslogado nao cresce: o Tarble sai, o tempo passa sem ele, e ele volta com o mesmo tanto -- pelo disco ----
			if (tarble != null)
			{
				double faltavaAoTarble = tarble.BebeRestanteS;
				bool saiu = mesa.SaiDoJogo(c[7], ContasDaBancadaDosFilhos[7]);
				double noDisco = mesa.NoDisco(ContasDaBancadaDosFilhos[7])?.BebeRestanteS ?? -1;
				TickDosBebes(600);   // dez minutos com ele fora
				ServerPlayer? deVolta = null;
				List<string> naVolta = Ouvir(() => deVolta = mesa.EntraNoMundo(c[7], ContasDaBancadaDosFilhos[7], "Tarble"));
				AfirmarFl("DESLOGADO NAO CRESCE: o Tarble sai, o disco guarda o que faltava, dez minutos de tique passam com ele fora, e ele volta com o mesmo tanto -- ainda bebe no pacote",
					saiu && noDisco == faltavaAoTarble && deVolta != null && deVolta.BebeRestanteS == faltavaAoTarble && MarcaDoBebe(deVolta).Bebe,
					$"saiu {saiu}, faltava {faltavaAoTarble:0}, disco {noDisco:0}, de volta {deVolta?.BebeRestanteS:0}");
				AfirmarFl("...e NO LOGIN ele le quanto falta, em minutos de jogo",
					naVolta.Any(x => x.Contains("Você é um bebê") && x.Contains($"faltam {(int)Math.Ceiling(faltavaAoTarble / 60)} minutos")), Ultimos(naVolta));
			}

			// ---- a hora acaba: ele cresce, a zona volta a ve-lo como ele se fez na criacao, e ele le que cresceu ----
			gohan.BebeRestanteS = 1.5;   // o fim da hora, sem esperar a hora
			TickDosBebes(1);
			bool aindaBebe = EhBebe(gohan);
			List<string> cresceu = Ouvir(() => TickDosBebes(1));
			AfirmarFl("A HORA ACABA E ELE CRESCE: com meio segundo sobrando ainda e bebe; no tique seguinte a hora zera, o pacote vai sem a marca (a roupa e o cabelo da ficha voltam no mesmo pacote) e ele le que cresceu",
				aindaBebe && gohan.BebeRestanteS == 0 && MarcaDoBebe(gohan) is { Bebe: false, Sobra: 0 } && cresceu.Any(x => x.Contains("Você cresceu")),
				Ultimos(cresceu));

			// ---- CONTRA-EXEMPLO do parto: a Pan nasce com o defeito ----
			ServerPlayer? panGrande = null;
			if (pan != null && mesa.Entra(c[13]) && mesa.Loga(c[13], ContasDaBancadaDosFilhos[13]))
			{
				CharacterDraft daPan = Ficha("Pan", "Human", "Female");
				daPan.FilhoDe = pan.Id;
				FilhoNasceGrandeDeTeste = true;
				try
				{
					c[13].CriarPersonagem(0, daPan);
					mesa.Bombeia(() => c[13].NoMundo || c[13].Recusa != null, 8000);
				}
				finally { FilhoNasceGrandeDeTeste = false; }
				panGrande = mesa.CorpoDe(ContasDaBancadaDosFilhos[13]);
			}
			AfirmarFl("CONTRA-EXEMPLO (defeito injetado: o filho nasce grande, como antes do pedido): a Pan (meio-Saiyajin) nasce sem hora de bebe -- a regua do parto REPROVA",
				panGrande is { BebeRestanteS: 0 } && panGrande.Race == Filhos.MeioSaiyajin, $"{c[13].Recusa} | {panGrande?.Race} {panGrande?.BebeRestanteS:0} s");

			// ============================================================ J) MENOR DE 18 NAO TEM FILHO (2026-12-09, o pedido 355)
			GD.Print("[filhos] -- J) o pedido 355: menor de 18 nao tem filho (o pedido, o sim, o bebe a caminho, o ovo, o parto, o Tuffle, a fusao, a subida) --");
			if (dende == null) { AfirmarFl("(o pedido 355) J. (montagem) o Dende nasceu do ovo: a secao J precisa dele", false); return; }
			AfirmarFl("(o pedido 355) J0. A SUBIDA VARREU A FILA: o servidor desta bancada chamou a varredura dos bebes de menores no boot",
				VarreduraDosBebes.Rodou, $"{VarreduraDosBebes}");
			if (BebeDe(videl) is { } sobraDaVidel) TirarOBebeDaFila(sobraDaVidel);

			// ---- J1: quem tem 17 nao pede nem e pedido ----
			LadoALado(videl, gohan);
			PorIdade(gohan, 17);
			List<string> gohan17 = Ouvir(() => UsarHabilidade(gohan, "filho_pedir"));
			PorIdade(gohan, 18);
			PorIdade(videl, 17);
			List<string> videl17 = Ouvir(() => UsarHabilidade(gohan, "filho_pedir"));
			AfirmarFl("(o pedido 355) J1. QUEM TEM 17 NAO PEDE NEM E PEDIDO: o Gohan de 17 ouve que e jovem demais (18 anos), e o de 18 ouve que a "
					+ "Videl de 17 e jovem demais -- e o pedido nao chega a ela",
				videl.PedidoDeFilho == null && gohan17.Any(x => x.Contains("você ainda é jovem demais para ter filhos (18 anos)"))
				&& videl17.Any(x => x.Contains("Videl ainda é jovem demais para ter filhos (18 anos)")), $"{Ultimos(gohan17)} || {Ultimos(videl17)}");
			Filhos.IdadeDeAntesDeTeste = true;
			try { UsarHabilidade(gohan, "filho_pedir"); }
			finally { Filhos.IdadeDeAntesDeTeste = false; }
			AfirmarFl("(o pedido 355) J1b. CONTRA-EXEMPLO (defeito injetado: a idade pra gerar de antes, os 16 do DM): o mesmo pedido pra Videl de 17 "
					+ "PASSA -- a regua de cima REPROVA", videl.PedidoDeFilho != null);
			videl.PedidoDeFilho = null;

			// ---- J2: o "sim" revalida a idade ----
			PorIdade(videl, 18);
			UsarHabilidade(gohan, "filho_pedir");
			bool pedidoNaMesa = videl.PedidoDeFilho != null;
			PorIdade(videl, 17);
			Filhos.IdadeDeAntesDeTeste = true;
			try { UsarHabilidade(videl, "filho_sim"); }
			finally { Filhos.IdadeDeAntesDeTeste = false; }
			BebeACaminho? simDeAntes = BebeDe(videl);
			AfirmarFl("(o pedido 355) J2b. CONTRA-EXEMPLO (defeito injetado: a idade de antes): a Videl de 17 aceita o pedido feito aos 18 e CONCEBE -- a "
					+ "regua de baixo REPROVA", pedidoNaMesa && simDeAntes != null);
			if (simDeAntes != null) TirarOBebeDaFila(simDeAntes);
			PorIdade(videl, 18);
			UsarHabilidade(gohan, "filho_pedir");
			bool pedidoAos18 = videl.PedidoDeFilho != null;
			PorIdade(videl, 17);
			List<string> simAos17 = Ouvir(() => UsarHabilidade(videl, "filho_sim"));
			AfirmarFl("(o pedido 355) J2. O 'SIM' REVALIDA A IDADE: o pedido saiu com a Videl de 18, ela voltou aos 17 antes de aceitar -- e o sim e "
					+ "recusado: bebe nenhum, e os dois ouvem o porque",
				pedidoAos18 && BebeDe(videl) == null && simAos17.Count(x => x.Contains("Videl ainda é jovem demais para ter filhos (18 anos)")) == 2,
				Ultimos(simAos17));
			videl.PedidoDeFilho = null;

			// ---- J3: o bebe a caminho de quem volta a ter menos de 18 (o lado da mae) ----
			BebeACaminho? daChichi = BebeDe(chichi);
			bool tinhaOBebe = daChichi is { Pai: "Goku", Mae: "Chichi" };
			MenorGuardaOBebeDeTeste = true;
			try { PorIdade(chichi, 10); }
			finally { MenorGuardaOBebeDeTeste = false; }
			AfirmarFl("(o pedido 355) J3b. CONTRA-EXEMPLO (defeito injetado: quem fica menor guarda o bebe): a Chichi volta aos 10 e o bebe do Goku "
					+ "continua a caminho -- a regua de baixo REPROVA", tinhaOBebe && BebeDe(chichi) == daChichi);
			PorIdade(chichi, 18);
			bool ficouAos18 = BebeDe(chichi) == daChichi;
			List<string> chichi10 = Ouvir(() => PorIdade(chichi, 10));
			string perdaDaChichi = $"o bebê de Goku e Chichi se perdeu: Chichi tem menos de {Filhos.IdadeMinimaParaFilhos} anos agora.";
			AfirmarFl("(o pedido 355) J3. QUEM VOLTA A TER MENOS DE 18 PERDE O BEBE A CAMINHO (o lado da mae): a Chichi de volta aos 18 o guarda; aos "
					+ "10 ele sai da fila, e o Goku e ela ouvem por que",
				tinhaOBebe && ficouAos18 && BebeDe(chichi) == null && _bebes.Bebes.All(x => x.Id != daChichi!.Id)
				&& chichi10.Count(x => x.Contains(perdaDaChichi)) == 2, Ultimos(chichi10));

			// ---- J4: so quem fica MENOR perde ----
			BebeACaminho? daGine = BebeDe(gine);
			PorIdade(gine, 20);
			bool aos20 = daGine != null && BebeDe(gine) == daGine;
			PorIdade(gine, 18);
			AfirmarFl("(o pedido 355) J4. SO QUEM FICA MENOR PERDE: a idade da Gine muda (20, e de volta aos 18) e o bebe do Lapis continua a caminho",
				aos20 && BebeDe(gine) == daGine, daGine != null ? $"#{daGine.Id} {daGine.Pai} e {daGine.Mae}" : "sem bebe");

			// ---- J5: o lado do PAI ----
			Amar(goku, bulma);
			Amar(bulma, goku);
			LadoALado(bulma, goku);
			UsarHabilidade(goku, "filho_pedir");
			UsarHabilidade(bulma, "filho_sim");
			BebeACaminho? daBulma = BebeDe(bulma);
			List<string> goku10 = Ouvir(() => PorIdade(goku, 10));
			string perdaDaBulma = $"o bebê de Goku e Bulma se perdeu: Goku tem menos de {Filhos.IdadeMinimaParaFilhos} anos agora.";
			AfirmarFl("(o pedido 355) J5. ...E O LADO DO PAI: o Goku concebe com a Bulma e volta aos 10 -- o bebe dela sai da fila, e os dois ouvem por que",
				daBulma is { Pai: "Goku", Mae: "Bulma" } && BebeDe(bulma) == null && goku10.Count(x => x.Contains(perdaDaBulma)) == 2, Ultimos(goku10));

			// ---- J6: o OVO de quem volta a ter menos de 18 ----
			List<string> ovoDoPiccolo = Ouvir(() => UsarHabilidade(piccolo, "filho_ovo"));
			BebeACaminho? ovo3 = BebeDe(piccolo);
			Obra? casca3 = ovo3 != null ? OvoNoChao(ovo3) : null;
			List<string> piccolo10 = Ouvir(() => PorIdade(piccolo, 10));
			string perdaDoOvo = $"o seu ovo se perdeu: você tem menos de {Filhos.IdadeMinimaParaFilhos} anos agora.";
			AfirmarFl("(o pedido 355) J6. ...E O OVO: o Piccolo poe um ovo aos 18 e volta aos 10 -- o ovo sai da fila e do chao, e ele ouve por que",
				ovo3 is { DeOvo: true } && casca3 != null && BebeDe(piccolo) == null && !_noChao.Contains(casca3)
				&& piccolo10.Count(x => x.Contains(perdaDoOvo)) == 1, $"{Ultimos(ovoDoPiccolo)} || {Ultimos(piccolo10)}");

			// ---- J7: o admin que escreve a idade (a ferramenta da ficha) passa pelo mesmo gancho ----
			BebeACaminho? daGine2 = BebeDe(gine);
			List<string> gine15 = Ouvir(() => PorNaFicha(goku, gine, "Idade", "15"));
			string perdaDaGine = $"o bebê de Lapis e Gine se perdeu: Gine tem menos de {Filhos.IdadeMinimaParaFilhos} anos agora.";
			AfirmarFl("(o pedido 355) J7. O ADMIN QUE POE 15 ANOS NA GINE (a ferramenta da ficha, sem desejo nenhum) tambem tira o bebe do Lapis da fila",
				daGine2 != null && gine.Idade == 15 && BebeDe(gine) == null && gine15.Count(x => x.Contains(perdaDaGine)) == 2, Ultimos(gine15));

			// ---- J8: o PARTO confere os pais -- o pai voltou a ter menos de 18 depois de conceber ----
			int DoGokuComABulma()
			{
				int id = PorUmBebeDeTeste("Goku", "Bulma", goku.Race, bulma.Race, goku.Ficha.BP, bulma.Ficha.BP);
				if (_bebes.Bebes.Find(x => x.Id == id) is { } injetado) { injetado.SigPai = goku.Assinatura; injetado.SigMae = bulma.Assinatura; }
				SalvarBebes();
				return id;
			}
			int doMenor = DoGokuComABulma();
			bool logou14 = mesa.Entra(c[14]) && mesa.Loga(c[14], ContasDaBancadaDosFilhos[14]);
			var listaAntes = c[14].Slots;
			CharacterDraft doBardock = Ficha("Bardock", "Human", "Male");
			doBardock.FilhoDe = doMenor;
			List<string> partoDoMenor = Ouvir(() =>
			{
				c[14].CriarPersonagem(0, doBardock);
				mesa.Bombeia(() => c[14].NoMundo || (c[14].Recusa != null && !ReferenceEquals(c[14].Slots, listaAntes)), 8000);
			});
			string recusaDoParto = c[14].Recusa ?? "";
			AfirmarFl("(o pedido 355) J8. O PARTO CONFERE OS PAIS: o bebe do Goku -- que voltou aos 10 depois de concebe-lo -- nao nasce: a ficha e "
					+ "recusada, nenhum corpo entra, o bebe sai da fila, a lista de vagas volta sem ele, e os pais ouvem por que",
				logou14 && !c[14].NoMundo && recusaDoParto.Contains("esse bebê não pode mais nascer: Goku tem menos de 18 anos agora")
				&& mesa.CorpoDe(ContasDaBancadaDosFilhos[14]) == null && _bebes.Bebes.All(x => x.Id != doMenor)
				&& !ReferenceEquals(c[14].Slots, listaAntes) && c[14].Bebe?.Id != doMenor && partoDoMenor.Count(x => x.Contains(perdaDaBulma)) == 2,
				$"{recusaDoParto} || {Ultimos(partoDoMenor)}");

			// ---- J9: ...e o OVO de quem o pos e voltou a ter menos de 18 ----
			BebeACaminho ovoDoMenor = Filhos.Ovo(_bebes.Proximo++, NowMs(), piccolo.Name, piccolo.Assinatura, piccolo.Race, piccolo.Ficha.Class,
				piccolo.Ficha.SaiyanLineage, piccolo.Ficha.BP);
			_bebes.Bebes.Add(ovoDoMenor);
			Obra? casca4 = ChaoDoOvo(piccolo) is { } lugar4 ? PorOOvoNoChao(piccolo, lugar4) : null;
			if (casca4 != null) ovoDoMenor.Ovo = casca4.Id;
			SalvarBebes();
			bool logou15 = mesa.Entra(c[15]) && mesa.Loga(c[15], ContasDaBancadaDosFilhos[15]);
			var listaDoNail = c[15].Slots;
			CharacterDraft doNail = Ficha("Nail", "Namekian", "Male", "Warrior clan");
			doNail.FilhoDe = ovoDoMenor.Id;
			List<string> partoDoOvo = Ouvir(() =>
			{
				c[15].CriarPersonagem(0, doNail);
				mesa.Bombeia(() => c[15].NoMundo || (c[15].Recusa != null && !ReferenceEquals(c[15].Slots, listaDoNail)), 8000);
			});
			AfirmarFl("(o pedido 355) J9. ...E O OVO DE QUEM O POS NAO CHOCA: o do Piccolo de 10 anos e recusado no parto, sai da fila e do chao, e ele "
					+ "ouve por que",
				logou15 && casca4 != null && !c[15].NoMundo && c[15].Recusa?.Contains("esse bebê não pode mais nascer: Piccolo tem menos de 18 anos") == true
				&& _bebes.Bebes.All(x => x.Id != ovoDoMenor.Id) && !_noChao.Contains(casca4) && partoDoOvo.Count(x => x.Contains(perdaDoOvo)) == 1,
				$"{c[15].Recusa} || {Ultimos(partoDoOvo)}");

			// ---- CONTRA-EXEMPLO do parto: o mesmo bebe do Goku de 10, com o parto sem conferir os pais ----
			int doMenor2 = DoGokuComABulma();
			CharacterDraft doBardock2 = Ficha("Bardock", "Human", "Male");
			doBardock2.FilhoDe = doMenor2;
			PartoSemConferirOsPaisDeTeste = true;
			try
			{
				c[14].CriarPersonagem(0, doBardock2);
				mesa.Bombeia(() => c[14].NoMundo, 8000);
			}
			finally { PartoSemConferirOsPaisDeTeste = false; }
			ServerPlayer? bardock = mesa.CorpoDe(ContasDaBancadaDosFilhos[14]);
			AfirmarFl("(o pedido 355) J8b. CONTRA-EXEMPLO (defeito injetado: o parto sem conferir os pais): o bebe do Goku de 10 anos NASCE -- a regua "
					+ "do parto REPROVA",
				c[14].NoMundo && bardock is { Idade: 0 } && bardock.Ficha.Race == Filhos.MeioSaiyajin, $"{c[14].Recusa} | {bardock?.Ficha.Race} de {bardock?.Idade}");

			// ---- J10: o NEO TUFFLE num corpo de crianca ----
			vegeta.Ficha.NeoTuffle = true;
			LadoALado(vegeta, dende);
			dende.Combate.Nocautear(600);
			List<string> entrouNoDende = Ouvir(() => UsarHabilidade(vegeta, "tuffle_possuir"));
			bool possuiu = PosseDoTuffleDe(vegeta.Id)?.Hospede == dende;
			int diferenca = vegeta.CorpoDaPosse?.DiferencaDeIdade ?? -999;
			bool veOOvo = VeOVerb(vegeta, "hab:filho_ovo");
			List<string> ovoDoTuffle = Ouvir(() => UsarHabilidade(vegeta, "filho_ovo"));
			bool semOvo = BebeDaMae(vegeta.Assinatura) == null;
			if (possuiu) UsarHabilidade(vegeta, "tuffle_sair");
			vegeta.Ficha.NeoTuffle = false;
			if (BebeDaMae(vegeta.Assinatura) is { } ovoDoVegeta) TirarOBebeDaFila(ovoDoVegeta);
			AfirmarFl("(o pedido 355) J10. O NEO TUFFLE NUM CORPO DE CRIANCA NAO TEM FILHO: o Vegeta (18) entra no Dende (0, Namekuseijin, raca de "
					+ "ovo), o corpo guarda a diferenca (-18), 'Pôr um ovo' nao acende, o aperto cru diz a idade (18) e ovo nenhum cai",
				possuiu && diferenca == -18 && !veOOvo && semOvo && ovoDoTuffle.Any(x => x.Contains("jovem demais para pôr um ovo (18 anos)")),
				$"possuiu {possuiu}, diferenca {diferenca}, verbo {veOOvo} | {Ultimos(entrouNoDende)} || {Ultimos(ovoDoTuffle)}");

			// ---- J11: a FUSAO com uma crianca ----
			PorIdade(videl, 18);
			LadoALado(videl, gohan);
			string semFusao = PorQueNaoTemFilho(gohan, videl);
			string comFusao;
			_fundidos[gohan.Id] = _fundidos[dende.Id] = new FusaoAtiva { Dono = gohan, Passageiro = dende };
			try { comFusao = PorQueNaoTemFilho(gohan, videl); }
			finally { _fundidos.Remove(gohan.Id); _fundidos.Remove(dende.Id); }
			AfirmarFl("(o pedido 355) J11. A FUSAO CONTA A IDADE DO MAIS NOVO: o Gohan (18) e a Videl (18) podem ter filho -- e o Gohan fundido com o "
					+ "Dende (0) ouve que e jovem demais (18 anos)",
				semFusao.Length == 0 && comFusao.Contains("você ainda é jovem demais para ter filhos (18 anos)"), $"'{semFusao}' / '{comFusao}'");

			// ---- J12: a VARREDURA DA SUBIDA -- o bebe concebido antes do pedido por quem tem menos de 18, com os dois fora do jogo ----
			bulma.Idade = 16;   // a idade GRAVADA de quem concebeu antes do pedido (sem o gancho: e o save de antes)
			bulma.Ficha.Idade = 16;
			bool saiuBulma = mesa.SaiDoJogo(c[2], ContasDaBancadaDosFilhos[2]);
			bool saiuVegeta = mesa.SaiDoJogo(c[5], ContasDaBancadaDosFilhos[5]);
			int bulmaNoDisco = mesa.NoDisco(ContasDaBancadaDosFilhos[2])?.Idade ?? -1;
			int vegetaNoDisco = mesa.NoDisco(ContasDaBancadaDosFilhos[5])?.Idade ?? -1;
			int videlNoDisco = mesa.NoDisco(ContasDaBancadaDosFilhos[11])?.Idade ?? -1;
			int doMenorVelho = PorUmBebeDeTeste("Vegeta", "Bulma", "Saiyan", "Human", 1000, 1000);
			int doAdultoVelho = PorUmBebeDeTeste("Vegeta", "Videl", "Saiyan", "Human", 1000, 1000);
			foreach (BebeACaminho velho in _bebes.Bebes)
			{
				if (velho.Id == doMenorVelho) { velho.SigPai = vegeta.Assinatura; velho.SigMae = bulma.Assinatura; }
				if (velho.Id == doAdultoVelho) { velho.SigPai = vegeta.Assinatura; velho.SigMae = videl.Assinatura; }
			}
			SalvarBebes();
			VarrerOsBebesDeMenores();
			AfirmarFl("(o pedido 355) J12. A SUBIDA VARRE A FILA PELA IDADE GRAVADA: com a Bulma (16 no disco) e o Vegeta (18) fora do jogo, o bebe "
					+ "dos dois sai da fila -- e o do Vegeta com a Videl (18), nao",
				saiuBulma && saiuVegeta && bulmaNoDisco == 16 && vegetaNoDisco == 18 && videlNoDisco == 18
				&& _bebes.Bebes.All(x => x.Id != doMenorVelho) && _bebes.Bebes.Any(x => x.Id == doAdultoVelho)
				&& VarreduraDosBebes is { Rodou: true, Tirados: 1 } && VarreduraDosBebes.Contas > 0,
				$"disco: Bulma {bulmaNoDisco}, Vegeta {vegetaNoDisco}, Videl {videlNoDisco} | varredura {VarreduraDosBebes}");
			if (_bebes.Bebes.Find(x => x.Id == doAdultoVelho) is { } doAdulto) TirarOBebeDaFila(doAdulto);

			// ---- J13: as falas novas tem ingles ----
			var ingles = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
			string perdaPt = chichi10.FirstOrDefault(x => x.Contains(perdaDaChichi)) ?? "";
			string ovoPt = piccolo10.FirstOrDefault(x => x.Contains(perdaDoOvo)) ?? "";
			(string Pt, string En)[] falas =
			[
				(perdaPt, "Goku and Chichi's baby was lost: Chichi is now under 18."),
				(ovoPt, "your egg was lost: you're now under 18."),
				(recusaDoParto, "that baby can no longer be born: Goku is now under 18. Choose again."),
			];
			AfirmarFl("(o pedido 355) J13. AS FALAS NOVAS TEM INGLES (o `lingua-en.json`): a perda do bebe, a do ovo e a recusa do parto",
				falas.All(f => f.Pt.Length > 0 && ingles.Traduzir(f.Pt) == f.En), string.Join(" | ", falas.Select(f => $"'{ingles.Traduzir(f.Pt)}'")));
		}
		catch (Exception e)
		{
			AfirmarFl("a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			AmorDeUmLadoSoDeTeste = false;
			FilhoSemHerancaDeTeste = false;
			Filhos.FilhosComoAntesDeTeste = false;
			FilhoNasceGrandeDeTeste = BebeNaoCresceDeTeste = BebeSemMarcaNoPacoteDeTeste = false;
			Filhos.IdadeDeAntesDeTeste = MenorGuardaOBebeDeTeste = PartoSemConferirOsPaisDeTeste = false;   // (o pedido 355)
			if (ModoDeRacas != modoAntes) EscolherModoDeRacas(modoAntes, "bancada dos filhos (volta)");
			_bebes = new BebesNoDisco();
			SalvarBebes();
			mesa.Fecha();
			ApagarContasDosFilhos();
			_filhosRodando = false;
			GD.Print($"[filhos] ================ {_flOk} OK, {_flFalhou} FALHA(S) ================");
		}
	}
}
