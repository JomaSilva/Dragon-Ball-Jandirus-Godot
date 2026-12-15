using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// A BANCADA DA ABSORCAO DO MAJIN (`--majinteste`).
///
/// Dono, 2026-10-09: *"cheque pra mim se a absorçao do majin ta funcionando e se o jogador absorvido vai pro
/// interior do corpo do majin enfrentar o clone do corpo original pra escapar (assim como era no DM)"*.
///
/// Tudo aqui passa pela porta de producao: o verb entra pelo `UsarHabilidade` (o `case` do
/// `C2S.Habilidade`), a imagem e dirigida pelo `TickDosCorposSemDono`, as saidas sao colhidas pelo
/// `TickDoMajin`, e quem sai do jogo passa pelo `DesfazerAAbsorcaoAoSair` que o `Drop` chama. A bancada so
/// monta a cena (corpos forjados sem `Peer`, como as outras de boot) e le o resultado.
///
/// O QUE ELA NAO VE e a tela: o cenario do interior desenhado, os botoes de expelir e a roupa no boneco
/// sao da `--diagmajin` (`Client/RoboDaAbsorcaoMajin.cs`), de janela.
///
/// COMO RODAR: `Godot --headless --path . --server --port 7989 --majinteste`
/// </summary>
public partial class GameServer
{
	private const int IdBaseDoMajinDeTeste = 94_300;

	private int _mjOk, _mjFalhou, _mjCorpos;
	private ZoneCollision? _mjMapa;
	private int _mjProximaPraca = 60;

	private static readonly ZoneKey ZonaDaBancadaDoMajin = new(ZoneKey.KindPremade, "Earth");

	private void AfirmarMj(string oque, bool passou, string detalhe = "")
	{
		if (passou) { _mjOk++; GD.Print($"[majin]   OK    {oque}"); return; }
		_mjFalhou++;
		GD.PrintErr($"[majin]   FALHA {oque}   {detalhe}");
	}

	public void RodarBancadaDaAbsorcaoMajin()
	{
		_mjOk = _mjFalhou = 0;
		GD.Print("[majin] ================ A ABSORCAO DO MAJIN ================");

		_mjMapa = MapaDaZonaOuCatalogo(ZonaDaBancadaDoMajin);
		AfirmarMj("a zona da bancada tem colisao carregada", _mjMapa != null);

		try
		{
			OLugar();
			AsContas();
			AsRecusasDoVerb();
			OJogadorEhSelado();
			AImagemLuta();
			VencerAImagemSolta();
			MorrerLaDentroSolta();
			OMajinCaidoSoltaTodos();
			ExpelirSolta();
			SairDoJogoDesfaz();
			ONpcEhDevorado();
			QuemViuSeEnfurece();
			NaoHaAtalhoPraFora();
			SobreAAguaCaiNaMargem();
			ONpcDevoradoFicaAoSair();
			AEscapadaEADigestao();
		}
		catch (Exception e)
		{
			AfirmarMj($"a bancada rodou inteira (estourou: {e.Message})", false, e.StackTrace ?? "");
		}
		finally
		{
			AbsorcaoMajin.GuardiaoVencidoNaoSoltaDeTeste = false;
			AbsorcaoMajin.NocauteNaoSoltaDeTeste = false;
			ClasseDePredio.QuemVoaAtravessaDeTeste = false;
			SairCospeOsDevoradosDeTeste = LoginSemDevoradosDeTeste = DevoradosSoNaSessaoDeTeste = ListaDoMajinCaladaNoLoginDeTeste = false;
			EscutaDaListaDoMajin = null;
			LimparABancadaDoMajin();
		}

		GD.Print($"[majin] ================ {_mjOk} passaram, {_mjFalhou} falharam ================");
	}

	// =====================================================================
	// OS CORPOS E A CENA
	// =====================================================================
	/// <summary>
	/// Uma praca 5x5 de CHAO SECO na Terra, cada chamada numa faixa nova (as familias nao se enxergam).
	///
	/// `ServeDeChao`, e nao `!BlockedCell`: agua nao e parede, e a primeira versao desta varredura pos as
	/// doze primeiras pracas no MAR (25 celulas de agua em 25). Quem e solto sobre a agua cai na margem --
	/// e as duas afirmacoes de "ao lado do Majin" reprovaram a 17 tiles. O caso virou a familia 14.
	/// </summary>
	private Vec2 PracaDoMajin()
	{
		const int T = ZoneCollision.TileSize;
		if (_mjMapa is { } mapa)
			for (int y = _mjProximaPraca; y < 240; y++)
				for (int x = 8; x < 240; x++)
				{
					bool livre = true;
					for (int dy = -2; dy <= 2 && livre; dy++)
						for (int dx = -2; dx <= 2 && livre; dx++)
							livre &= mapa.ServeDeChao(x + dx, y + dy);
					if (!livre) continue;
					_mjProximaPraca = y + 6;
					return new Vec2(x * T + T / 2f, y * T + T / 2f);
				}

		AfirmarMj("achei uma praca 5x5 de chao seco no mapa da bancada", false, "varredura falhou");
		return new Vec2(64, 64);
	}

	/// <summary>
	/// Um corpo de bancada. `pessoa` da CONTA e SLOT -- a assinatura que o `EhPessoa` pede: e ela que separa o
	/// jogador (selado) do NPC (devorado). `majin` da a raca e a skill que concede o verb.
	/// </summary>
	private ServerPlayer ForjarMj(string nome, Vec2 onde, double bp, bool majin = false, bool pessoa = true)
	{
		int n = _mjCorpos++;
		string raca = majin ? "Majin" : "Human";
		var novo = new ServerPlayer
		{
			Id = IdBaseDoMajinDeTeste + n,
			Peer = null,
			Name = nome,
			Race = raca,
			Genero = "Male",
			Idade = 25,
			Zone = ZonaDaBancadaDoMajin,
			Pos = onde,
			Conta = pessoa ? $"bancada_majin_{n}" : "",
			Slot = pessoa ? 0 : -1,
			Ficha = new Fighter { Race = raca, BP = bp },
			Livro = new Jandirus.Core.Skills.SkillBook(),
		};
		novo.Ficha.Class = "Normal";
		PorNoMundo(novo);
		novo.Ficha.Ki = novo.Ficha.MaxKi;
		novo.Ficha.Tick(agoraMs: NowMs());   // o `expressedBP` sai do `PowerLevel`, e nao do `Statify`
		if (majin) novo.Livro.Dar(AbsorcaoMajin.Skill);
		return novo;
	}

	/// <summary>Derruba um corpo saudavel pelo nocaute de producao, por tempo de sobra.</summary>
	private static void DerrubarMj(ServerPlayer pl) => pl.Combate.Nocautear(600);

	/// <summary>
	/// Aperta o botao, depois de vencer a recarga de 2 s (a bancada nao espera o relogio) -- (2026-12-09) e a digestao do NPC (o pedido
	/// 343): as familias daqui medem outra coisa, e quem mede a digestao e a 16, pelo aperto dela.
	/// </summary>
	private void ApertarAbsorver(ServerPlayer majin)
	{
		_prontoAbsorver.Remove(majin.Id);
		majin.Ficha.majin_digestao_ate = 0;   // (2026-12-09, o pedido 343) nem a digestao do NPC
		UsarHabilidade(majin, "absorver");
	}

	/// <summary>Um Majin de pe e uma vitima nocauteada a um tile dele, numa praca livre.</summary>
	private (ServerPlayer Majin, ServerPlayer Vitima) CenaMj(string rotulo, double bpDoMajin = 1_000_000, double bpDaVitima = 400_000)
	{
		Vec2 praca = PracaDoMajin();
		ServerPlayer majin = ForjarMj($"bancada: o Majin ({rotulo})", praca, bpDoMajin, majin: true);
		ServerPlayer vitima = ForjarMj($"bancada: a vitima ({rotulo})", praca + new Vec2(ZoneCollision.TileSize, 0), bpDaVitima);
		DerrubarMj(vitima);
		return (majin, vitima);
	}

	private ServerPlayer? ImagemDe(ServerPlayer majin, ServerPlayer preso)
	{
		AbsorvidoPeloMajin? rec = AbsorvidosPor(majin.Id).FirstOrDefault(r => r.Quem == preso.Id);
		return rec != null && _players.TryGetValue(rec.Guardiao, out ServerPlayer? g) ? g : null;
	}

	private void LimparABancadaDoMajin()
	{
		foreach (ServerPlayer pl in _players.Values.ToList())
		{
			bool daBancada = pl.Id >= IdBaseDoMajinDeTeste && pl.Id < IdBaseDoMajinDeTeste + 1000;
			bool imagem = pl.PresoGuardado >= IdBaseDoMajinDeTeste && pl.PresoGuardado < IdBaseDoMajinDeTeste + 1000;
			if (!daBancada && !imagem) continue;
			_dentroDoMajin.Remove(pl.Id);
			_prontoAbsorver.Remove(pl.Id);
			EsquecerTecnicas(pl.Id);
			_players.Remove(pl.Id);
			ZoneList(pl.Zone.Hash).Remove(pl);
		}
		// os cadaveres e bonecos da bancada moram so na lista da zona
		foreach (ServerPlayer pl in ZoneList(ZonaDaBancadaDoMajin.Hash).ToList())
			if (pl.Name.StartsWith("bancada: ", StringComparison.Ordinal) || pl.NomeDeQuemMorreu.StartsWith("bancada: ", StringComparison.Ordinal))
				ZoneList(ZonaDaBancadaDoMajin.Hash).Remove(pl);
	}

	// =====================================================================
	// 1. O LUGAR
	// =====================================================================
	private void OLugar()
	{
		GD.Print("[majin] --- 1. o lugar: o bolsao de carne (`build_majin_pocket`) ---");
		TerrenoGerado planta = InteriorDoMajin.Planta();
		ZoneCollision col = planta.Colisao;
		int n = InteriorDoMajin.Lado;

		AfirmarMj($"a planta tem {n}x{n} (`MAJIN_POCKET_SIZE 100`)", planta.Largura == 100 && planta.Altura == 100, $"{planta.Largura}x{planta.Altura}");

		int paredesNaBorda = 0, livresNoMiolo = 0;
		for (int y = 0; y < n; y++)
			for (int x = 0; x < n; x++)
			{
				bool borda = x == 0 || y == 0 || x == n - 1 || y == n - 1;
				if (borda && col.BlockedCell(x, y)) paredesNaBorda++;
				if (!borda && !col.BlockedCell(x, y)) livresNoMiolo++;
			}
		AfirmarMj("a borda inteira e parede e o miolo inteiro e chao", paredesNaBorda == 4 * n - 4 && livresNoMiolo == (n - 2) * (n - 2),
				  $"{paredesNaBorda} paredes na borda (de {4 * n - 4}), {livresNoMiolo} livres no miolo (de {(n - 2) * (n - 2)})");

		AfirmarMj("`destroyable = 0`: nem o chao nem a parede se quebram", col.Indestrutivel(50, 50) && col.Indestrutivel(0, 50));
		AfirmarMj("...e o unico ponto por onde uma celula cai recusa as duas (`DerrubarCelula`)",
				  !DerrubarCelula(InteriorDoMajin.De(1), 50, 50) && !DerrubarCelula(InteriorDoMajin.De(1), 0, 50));

		AfirmarMj("a parede barra QUEM VOA (`Enter()` devolve 0 pra todo mob)", col.Bloqueia(0, 50, ModoDeTravessia.PorCima) && col.Bloqueia(99, 50, ModoDeTravessia.PorCima));
		AfirmarMj("...e o chao nao barra ninguem", !col.Bloqueia(50, 50, ModoDeTravessia.PorCima) && !col.Bloqueia(50, 50, ModoDeTravessia.APe));
		try
		{
			ClasseDePredio.QuemVoaAtravessaDeTeste = true;
			AfirmarMj("(defeito injetado: parede comum, que quem voa atravessa) a mesma pergunta diz que o prisioneiro sairia voando",
					  !col.Bloqueia(0, 50, ModoDeTravessia.PorCima));
		}
		finally { ClasseDePredio.QuemVoaAtravessaDeTeste = false; }

		ZoneKey a = InteriorDoMajin.De(7), b = InteriorDoMajin.De(8);
		AfirmarMj("a zona carrega o Majin: `De(7)` e interior, e o anfitriao e o 7", InteriorDoMajin.EhOInterior(a) && InteriorDoMajin.Anfitriao(a) == 7);
		AfirmarMj("dois Majins, dois bolsoes (hashes diferentes) da MESMA planta -- e cada um com a COPIA dele do mapa (a planta nao e de ninguem)",
				  a.Hash != b.Hash
				  && MapaDaZonaOuCatalogo(a) is { } mapaDoA && MapaDaZonaOuCatalogo(b) is { } mapaDoB
				  && mapaDoA.SaiuDe(col) && mapaDoB.SaiuDe(col)
				  && !ReferenceEquals(mapaDoA, mapaDoB) && !ReferenceEquals(mapaDoA, col));
		AfirmarMj("zona que nao e interior nao tem anfitriao", InteriorDoMajin.Anfitriao(ZonaDaBancadaDoMajin) == 0 && !InteriorDoMajin.EhOInterior(DimensaoMental.De(7)));

		var rng = new Random(1234);
		int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
		bool guardaNoLugar = true;
		for (int i = 0; i < 20_000; i++)
		{
			(int X, int Y) c = InteriorDoMajin.CelDoPrisioneiro(rng);
			minX = Math.Min(minX, c.X); maxX = Math.Max(maxX, c.X); minY = Math.Min(minY, c.Y); maxY = Math.Max(maxY, c.Y);
			(int X, int Y) g = InteriorDoMajin.CelDoGuardiao(c);
			guardaNoLugar &= g.Y == c.Y && g.X == Math.Min(c.X + 3, 97) && !col.BlockedCell(g.X, g.Y);
		}
		AfirmarMj("o prisioneiro cai em `rand(8, 92)` nos dois eixos (7..91 em base zero)", minX == 7 && maxX == 91 && minY == 7 && maxY == 91,
				  $"x {minX}..{maxX}, y {minY}..{maxY}");
		AfirmarMj("a imagem nasce tres celulas ao lado, na mesma linha, sem encostar na parede (`min(px+3, psz-2)`)", guardaNoLugar);
	}

	// =====================================================================
	// 2. AS CONTAS
	// =====================================================================
	private void AsContas()
	{
		GD.Print("[majin] --- 2. as contas (10% do BP, metade do poder, a vida do vencido) ---");
		AfirmarMj("o bonus e 10% do BP da vitima, com o PISO do `round()` do DM", AbsorcaoMajin.BonusDeBp(12_345.9) == 1234 && AbsorcaoMajin.BonusDeBp(400_000) == 40_000,
				  $"{AbsorcaoMajin.BonusDeBp(12_345.9)} e {AbsorcaoMajin.BonusDeBp(400_000)}");
		AfirmarMj("a imagem tem METADE do poder expresso do Majin, piso 1", AbsorcaoMajin.BpDoGuardiao(1001) == 500 && AbsorcaoMajin.BpDoGuardiao(1) == 1 && AbsorcaoMajin.BpDoGuardiao(0) == 1);
		AfirmarMj("vencida = nocauteada, morta ou com a vida em 15 (`KO || dead || HP <= 15`)",
				  AbsorcaoMajin.GuardiaoVencido(true, false, 100) && AbsorcaoMajin.GuardiaoVencido(false, true, 100)
				  && AbsorcaoMajin.GuardiaoVencido(false, false, 15) && !AbsorcaoMajin.GuardiaoVencido(false, false, 15.01));
		AfirmarMj("o meio-sangue de Majin tambem sela (`Race == \"Majin\" || Parent_Race == \"Majin\"`)",
				  AbsorcaoMajin.EhMajin("Majin", "") && AbsorcaoMajin.EhMajin("Human", "Majin") && !AbsorcaoMajin.EhMajin("Human", "Saiyan"));
		AfirmarMj("o `guard_watch` olha a cada 0,8 s", Math.Abs(AbsorcaoMajin.SegundosEntreOlhadas - 0.8) < 1e-9, $"{AbsorcaoMajin.SegundosEntreOlhadas}");
	}

	// =====================================================================
	// 3. O VERB RECUSA
	// =====================================================================
	private void AsRecusasDoVerb()
	{
		GD.Print("[majin] --- 3. o verb recusa (sem a skill, alvo de pe, caido, em recarga) ---");
		(ServerPlayer majin, ServerPlayer vitima) = CenaMj("recusas");

		string Ouvir(Action gesto)
		{
			List<string>? antes = EscutaDeAvisos;
			EscutaDeAvisos = [];
			try { gesto(); return string.Join(" | ", EscutaDeAvisos); }
			finally { EscutaDeAvisos = antes; }
		}
		bool Dentro() => DentroDeUmMajin(vitima);

		majin.Livro = new Jandirus.Core.Skills.SkillBook();   // sem a Buu Absorb
		string semSkill = Ouvir(() => ApertarAbsorver(majin));
		AfirmarMj("Majin que nao comprou a Buu Absorb ouve onde ela mora, e nao absorve", !Dentro() && semSkill.Contains("Buu Absorb"), semSkill);
		majin.Livro.Dar(AbsorcaoMajin.Skill);

		vitima.Ficha.KO = false;
		string dePe = Ouvir(() => ApertarAbsorver(majin));
		AfirmarMj("alvo DE PE nao e absorvido (`They must be knocked out and alive`)", !Dentro() && dePe.Contains("NOCAUTEADO"), dePe);
		DerrubarMj(vitima);

		vitima.Ficha.dead = true;
		string morto = Ouvir(() => ApertarAbsorver(majin));
		AfirmarMj("alvo MORTO nao e absorvido", !Dentro() && morto.Contains("NOCAUTEADO"), morto);
		vitima.Ficha.dead = false;

		DerrubarMj(majin);
		string caido = Ouvir(() => ApertarAbsorver(majin));
		AfirmarMj("Majin caido nao absorve (`!usr.KO`)", !Dentro() && caido.Length > 0, caido);
		majin.Combate.Levantar();

		majin.Selo.Preso = true;
		string selado = Ouvir(() => ApertarAbsorver(majin));
		AfirmarMj("Majin SELADO nao absorve (`usr.Planet != \"Sealed\"`)", !Dentro() && selado.Contains("selado"), selado);
		majin.Selo.Preso = false;

		_prontoAbsorver[majin.Id] = NowMs() + 1500;
		string cedo = Ouvir(() => UsarHabilidade(majin, "absorver"));
		AfirmarMj("dentro dos 2 s do `absorbing` o verb recusa", !Dentro() && cedo.Length > 0, cedo);

		ServerPlayer humano = ForjarMj("bancada: humano", majin.Pos + new Vec2(0, ZoneCollision.TileSize), 900_000);
		AfirmarMj("quem bifurca o verb e a RACA do corpo: o Majin sela, o resto segue pro ramo que ja existia", CorpoDeMajin(majin) && !CorpoDeMajin(humano));
		humano.Ficha.ParentRace = "Majin";
		AfirmarMj("...e o filho de Majin conta (`Parent_Race`)", CorpoDeMajin(humano));
	}

	// =====================================================================
	// 4. O JOGADOR E SELADO
	// =====================================================================
	private void OJogadorEhSelado()
	{
		GD.Print("[majin] --- 4. o jogador e selado: vai VIVO pro interior, e o Majin fica com 10%, os verbs e a roupa ---");
		(ServerPlayer majin, ServerPlayer vitima) = CenaMj("selar");

		// a vitima sabe uma tecnica que o Majin nao sabe, e veste uma peca
		const string skillDaVitima = "/datum/skill/ki/Afterimage";
		vitima.Livro.Dar(skillDaVitima);
		List<string> verbsDaVitima = TecnicasDe(vitima);
		string? verbNovo = verbsDaVitima.FirstOrDefault(v => !SabeTecnica(majin, v));
		AfirmarMj("(montagem) a vitima sabe pelo menos um verb que o Majin nao sabe", verbNovo != null, string.Join(",", verbsDaVitima));
		vitima.Visual.Roupa.Add(new Jandirus.Core.Appearance.PecaDeRoupa("bancada/colete"));
		int roupaDoMajinNoDisco = majin.Visual.Roupa.Count;

		// ferida de verdade, pra "chega inteiro" medir alguma coisa
		foreach (BodyPart p in vitima.Combate.Corpo.Partes) p.Vida = p.VidaMax * 0.3;
		vitima.Combate.SincronizarVida();
		vitima.Ficha.Ki = 1;

		majin.Ficha.PowerLevel();
		double exprAntes = majin.Ficha.expressedBP;
		double bonus = AbsorcaoMajin.BonusDeBp(vitima.Ficha.BP);

		ApertarAbsorver(majin);

		ZoneKey interior = InteriorDoMajin.De(majin.Id);
		AfirmarMj("a vitima esta DENTRO do Majin (a zona dela e o interior dele)", vitima.Zone.Equals(interior), vitima.Zone.ToString());
		AfirmarMj("...e saiu da lista da zona de fora e entrou na de dentro", !ZoneList(ZonaDaBancadaDoMajin.Hash).Contains(vitima) && ZoneList(interior.Hash).Contains(vitima));
		int cx = (int)MathF.Floor(vitima.Pos.X / 32), cy = (int)MathF.Floor(vitima.Pos.Y / 32);
		AfirmarMj("...num ponto do sorteio (7..91)", cx is >= 7 and <= 91 && cy is >= 7 and <= 91, $"celula ({cx},{cy})");
		AfirmarMj("ela chega ACORDADA (o nocaute foi desfeito)", !vitima.Ficha.KO && vitima.Combate.NocauteRestante == 0);
		AfirmarMj("...INTEIRA (todo membro no maximo)", vitima.Combate.Corpo.Partes.All(p => p.Decepado || p.Vida >= p.VidaMax - 1e-6), $"vida {vitima.Combate.Corpo.Vida():0.#}");
		AfirmarMj("...com o Ki cheio", vitima.Ficha.Ki >= vitima.Ficha.MaxKi - 1e-6, $"{vitima.Ficha.Ki:0.#} de {vitima.Ficha.MaxKi:0.#}");
		AfirmarMj("...e VIVA", !vitima.Ficha.dead);

		AfirmarMj($"o Majin ganhou 10% do BP dela (`majin_absorb_bp` = {bonus:0})", Math.Abs(majin.Ficha.majin_absorb_bp - bonus) < 0.5, $"{majin.Ficha.majin_absorb_bp}");
		double esperado = exprAntes * (majin.Ficha.BP + bonus) / majin.Ficha.BP;
		AfirmarMj("...e ele ENTRA NO PODER EXPRESSO, somado na base", Math.Abs(majin.Ficha.expressedBP - esperado) / esperado < 0.01,
				  $"expresso {exprAntes:0} -> {majin.Ficha.expressedBP:0} (esperado ~{esperado:0})");

		AfirmarMj($"o Majin passou a saber o verb da vitima (`{verbNovo}`)", verbNovo != null && SabeTecnica(majin, verbNovo) && TecnicasDe(majin).Contains(verbNovo));
		AbsorvidoPeloMajin? rec = AbsorvidosPor(majin.Id).FirstOrDefault();
		AfirmarMj("...e o registro guarda SO os verbs que ele nao tinha", rec != null && verbNovo != null && rec.Verbos.Contains(verbNovo) && !rec.Verbos.Contains(AbsorcaoMajin.Verbo),
				  rec == null ? "sem registro" : string.Join(",", rec.Verbos));

		AfirmarMj("o Majin VESTE a roupa da vitima (o que o mundo ve)", VisualVisivel(majin).Roupa.Any(p => p.Caminho == "bancada/colete"));
		AfirmarMj("...e a aparencia dele que vai pro disco nao foi tocada", majin.Visual.Roupa.Count == roupaDoMajinNoDisco);

		ServerPlayer? g = ImagemDe(majin, vitima);
		AfirmarMj("ha uma IMAGEM do Majin la dentro, na zona do interior", g != null && g.Zone.Equals(interior));
		if (g == null) return;
		int gx = (int)MathF.Floor(g.Pos.X / 32), gy = (int)MathF.Floor(g.Pos.Y / 32);
		AfirmarMj("...tres celulas ao lado do prisioneiro", gy == cy && gx == Math.Min(cx + 3, 97), $"imagem ({gx},{gy}), preso ({cx},{cy})");
		AfirmarMj("...com o nome dele", g.Name.Contains(majin.Name), g.Name);
		AfirmarMj("...com o corpo dele e SEM roupa nenhuma (la so o icone, o cabelo e os olhos sao copiados)", g.Race == majin.Race
				  && g.Visual.Corpo == majin.Visual.Corpo && g.Visual.Cabelo == majin.Visual.Cabelo && g.Visual.Roupa.Count == 0,
				  $"{g.Visual.Roupa.Count} peca(s)");
		AfirmarMj($"...com METADE do poder expresso do Majin de antes ({AbsorcaoMajin.BpDoGuardiao(exprAntes):0})", Math.Abs(g.Ficha.BP - AbsorcaoMajin.BpDoGuardiao(exprAntes)) < 0.5, $"{g.Ficha.BP}");
		AfirmarMj("...com os sete stats de combate dele", g.Ficha.physoff == majin.Ficha.physoff && g.Ficha.physdef == majin.Ficha.physdef && g.Ficha.technique == majin.Ficha.technique
				  && g.Ficha.kioff == majin.Ficha.kioff && g.Ficha.kidef == majin.Ficha.kidef && g.Ficha.kiskill == majin.Ficha.kiskill && g.Ficha.speed == majin.Ficha.speed);
		AfirmarMj("...que guarda ESTE prisioneiro, nao mata e nao regenera como um Majin", g.PresoGuardado == vitima.Id && !g.Combate.Letal
				  && !g.Combate.Corpo.Regen.CuraEmCombate && !g.Combate.Corpo.RegeneraDecepado);
		AfirmarMj("...sem papel de NPC do mundo e sem conta (ela nao conta como gente nem como habitante)", !EhJogador(g) && !EhNpcDoMundo(g) && !EhPessoa(g));
		AfirmarMj("...e que sabe voar atras de quem voa (a maestria de Ki do Majin, com piso no voo)", PodeVoar(g));
	}

	// =====================================================================
	// 5. A IMAGEM LUTA
	// =====================================================================
	private void AImagemLuta()
	{
		GD.Print("[majin] --- 5. a imagem vai pra cima do prisioneiro (o `foundTarget`), pelo tique de producao ---");
		(ServerPlayer majin, ServerPlayer vitima) = CenaMj("luta");
		ApertarAbsorver(majin);
		ServerPlayer? g = ImagemDe(majin, vitima);
		if (g == null) { AfirmarMj("(montagem) a imagem nasceu", false); return; }

		float antes = Vec2.Distance(g.Pos, vitima.Pos);
		double vidaAntes = vitima.Combate.Corpo.Vida();
		bool agrediu = false;
		for (int i = 0; i < 30 * 12 && !agrediu; i++)
		{
			TickDosCorposSemDono(Protocol.TickSeconds);
			agrediu = vitima.Combate.Corpo.Vida() < vidaAntes - 1e-9 || vitima.Combate.EmCombate > 0;
		}
		AfirmarMj("a imagem fechou a distancia e partiu pra cima do prisioneiro", agrediu && Vec2.Distance(g.Pos, vitima.Pos) < antes,
				  $"distancia {antes:0} -> {Vec2.Distance(g.Pos, vitima.Pos):0} px; vida do preso {vidaAntes:0.##} -> {vitima.Combate.Corpo.Vida():0.##}; em combate {vitima.Combate.EmCombate:0.#}");

		// o pino: lutar rende BP a todo corpo, e a imagem nao pode crescer
		g.Ficha.BP *= 3;
		TickDosCorposSemDono(Protocol.TickSeconds);
		AfirmarMj("o BP da imagem e PINADO (o `NPCTicker` dela)", Math.Abs(g.Ficha.BP - g.BpDoGuardiao) < 0.5, $"{g.Ficha.BP} contra {g.BpDoGuardiao}");

		// some sozinha se o prisioneiro sair por uma porta que nao a soltou
		ZoneList(vitima.Zone.Hash).Remove(vitima);
		vitima.Zone = ZonaDaBancadaDoMajin;
		ZoneList(vitima.Zone.Hash).Add(vitima);
		int idDaImagem = g.Id;
		TickDosCorposSemDono(Protocol.TickSeconds);
		AfirmarMj("prisioneiro levado embora por outra porta: a imagem se desfaz", !_players.ContainsKey(idDaImagem));
		TickDoMajin(Protocol.TickSeconds);
		AfirmarMj("...e o Majin perde o que tinha por causa dele", AbsorvidosPor(majin.Id).Count == 0 && majin.Ficha.majin_absorb_bp == 0, $"{majin.Ficha.majin_absorb_bp}");
	}

	// =====================================================================
	// 6. VENCER A IMAGEM
	// =====================================================================
	private void VencerAImagemSolta()
	{
		GD.Print("[majin] --- 6. saida 1: VENCER A IMAGEM (`guard_watch`) ---");

		// (a) nocauteada
		(ServerPlayer majin, ServerPlayer vitima) = CenaMj("vencer");
		const string skillDaVitima = "/datum/skill/ki/Afterimage";
		vitima.Livro.Dar(skillDaVitima);
		string? verbNovo = TecnicasDe(vitima).FirstOrDefault(v => !SabeTecnica(majin, v));
		vitima.Visual.Roupa.Add(new Jandirus.Core.Appearance.PecaDeRoupa("bancada/faixa"));
		ApertarAbsorver(majin);
		ServerPlayer? g = ImagemDe(majin, vitima);
		if (g == null) { AfirmarMj("(montagem) a imagem nasceu", false); return; }
		int idDaImagem = g.Id;

		TickDoMajin(AbsorcaoMajin.SegundosEntreOlhadas);
		AfirmarMj("com a imagem de pe, ninguem sai", DentroDeUmMajin(vitima));

		DerrubarMj(g);
		try
		{
			AbsorcaoMajin.GuardiaoVencidoNaoSoltaDeTeste = true;
			TickDoMajin(AbsorcaoMajin.SegundosEntreOlhadas);
			AfirmarMj("(defeito injetado: vencer a imagem nao solta) a imagem some e o prisioneiro CONTINUA la dentro",
					  DentroDeUmMajin(vitima) && !_players.ContainsKey(idDaImagem));
		}
		finally { AbsorcaoMajin.GuardiaoVencidoNaoSoltaDeTeste = false; }

		List<string>? antes = EscutaDeAvisos;
		EscutaDeAvisos = [];
		string avisos;
		try { TickDoMajin(AbsorcaoMajin.SegundosEntreOlhadas); avisos = string.Join(" | ", EscutaDeAvisos); }
		finally { EscutaDeAvisos = antes; }

		AfirmarMj("imagem vencida: o prisioneiro SAI", !DentroDeUmMajin(vitima) && vitima.Zone.Equals(majin.Zone), vitima.Zone.ToString());
		AfirmarMj("...ao lado do Majin", Vec2.Distance(vitima.Pos, majin.Pos) <= 3 * ZoneCollision.TileSize, $"{Vec2.Distance(vitima.Pos, majin.Pos):0} px");
		AfirmarMj("...e sai de PE (so sai nocauteado quando o proprio Majin caiu)", !vitima.Ficha.KO);
		AfirmarMj("o Majin perde os 10%", majin.Ficha.majin_absorb_bp == 0, $"{majin.Ficha.majin_absorb_bp}");
		AfirmarMj("...e os verbs emprestados", verbNovo != null && !SabeTecnica(majin, verbNovo) && majin.VerbosAbsorvidos == null);
		AfirmarMj("...e fica sabendo (`A prisoner has overpowered your image and torn free!`)", avisos.Contains("venceu a sua imagem"), avisos);
		AfirmarMj("a roupa da ultima refeicao FICA ate a proxima (o guarda-roupa do DM: so a absorcao seguinte a troca)",
				  VisualVisivel(majin).Roupa.Any(p => p.Caminho == "bancada/faixa"));
		AfirmarMj("nao sobrou registro nem imagem", AbsorvidosPor(majin.Id).Count == 0 && !_players.ContainsKey(idDaImagem));

		// (b) de pe, com a vida em 15
		(ServerPlayer majin2, ServerPlayer vitima2) = CenaMj("vencer por vida");
		ApertarAbsorver(majin2);
		ServerPlayer? g2 = ImagemDe(majin2, vitima2);
		if (g2 == null) { AfirmarMj("(montagem) a segunda imagem nasceu", false); return; }
		g2.Ficha.HP = 15.5;
		TickDoMajin(AbsorcaoMajin.SegundosEntreOlhadas);
		AfirmarMj("imagem de pe com 15,5 de vida: ainda nao", DentroDeUmMajin(vitima2));
		g2.Ficha.HP = 15;
		TickDoMajin(AbsorcaoMajin.SegundosEntreOlhadas);
		AfirmarMj("imagem de pe com 15 de vida: vencida (`HP <= 15`)", !DentroDeUmMajin(vitima2));

		// (c) a olhada tem cadencia
		(ServerPlayer majin3, ServerPlayer vitima3) = CenaMj("cadencia");
		ApertarAbsorver(majin3);
		if (ImagemDe(majin3, vitima3) is not { } g3) { AfirmarMj("(montagem) a terceira imagem nasceu", false); return; }
		_relogioDosGuardioes = 0;
		DerrubarMj(g3);
		TickDoMajin(0.3);
		AfirmarMj("a olhada e a cada 0,8 s: 0,3 s depois da queda ela ainda nao viu", DentroDeUmMajin(vitima3));
		TickDoMajin(0.6);
		AfirmarMj("...e ao fechar os 0,8 s, viu", !DentroDeUmMajin(vitima3));
	}

	// =====================================================================
	// 7. MORRER LA DENTRO
	// =====================================================================
	private void MorrerLaDentroSolta()
	{
		GD.Print("[majin] --- 7. saida 2: MORRER LA DENTRO (`Death.dm:9`) ---");
		(ServerPlayer majin, ServerPlayer vitima) = CenaMj("morrer");
		ApertarAbsorver(majin);
		int idDaImagem = ImagemDe(majin, vitima)?.Id ?? 0;

		vitima.Combate.Morrer(ignorarSeguro: true);
		TickDoMajin(Protocol.TickSeconds);
		AfirmarMj("quem morre la dentro e solto no mesmo tique, sem esperar a olhada", !DentroDeUmMajin(vitima) && vitima.Zone.Equals(majin.Zone));
		AfirmarMj("...continua morto (a morte segue o caminho dela do lado de fora)", vitima.Ficha.dead);
		AfirmarMj("...o Majin perde os 10% e a imagem some", majin.Ficha.majin_absorb_bp == 0 && !_players.ContainsKey(idDaImagem));
	}

	// =====================================================================
	// 8. O MAJIN CAI
	// =====================================================================
	private void OMajinCaidoSoltaTodos()
	{
		GD.Print("[majin] --- 8. saida 3: O MAJIN CAI (`KO()` -> `majin_escape_all`) ---");
		(ServerPlayer majin, ServerPlayer a) = CenaMj("cair");
		ServerPlayer b = ForjarMj("bancada: a segunda vitima", majin.Pos + new Vec2(0, ZoneCollision.TileSize), 250_000);
		ServerPlayer npc = ForjarMj("bancada: o NPC devorado", majin.Pos + new Vec2(-ZoneCollision.TileSize, 0), 100_000, pessoa: false);
		DerrubarMj(b);
		DerrubarMj(npc);

		ApertarAbsorver(majin);
		ApertarAbsorver(majin);
		ApertarAbsorver(majin);
		double soma = AbsorcaoMajin.BonusDeBp(400_000) + AbsorcaoMajin.BonusDeBp(250_000) + AbsorcaoMajin.BonusDeBp(100_000);
		AfirmarMj("tres absorcoes: dois presos la dentro e um NPC devorado", DentroDeUmMajin(a) && DentroDeUmMajin(b) && npc.Ficha.dead && AbsorvidosPor(majin.Id).Count == 3,
				  $"a dentro={DentroDeUmMajin(a)}, b dentro={DentroDeUmMajin(b)}, npc morto={npc.Ficha.dead}, registros={AbsorvidosPor(majin.Id).Count}");
		AfirmarMj($"...e os tres bonus somados ({soma:0})", Math.Abs(majin.Ficha.majin_absorb_bp - soma) < 0.5, $"{majin.Ficha.majin_absorb_bp}");
		AfirmarMj("...cada preso com a SUA imagem, e o devorado sem nenhuma", ImagemDe(majin, a) != null && ImagemDe(majin, b) != null
				  && ImagemDe(majin, a) != ImagemDe(majin, b) && AbsorvidosPor(majin.Id).Count(r => r.Guardiao != 0) == 2);
		AfirmarMj("...no MESMO bolsao (um interior por Majin)", a.Zone.Equals(b.Zone));

		DerrubarMj(majin);
		try
		{
			AbsorcaoMajin.NocauteNaoSoltaDeTeste = true;
			TickDoMajin(Protocol.TickSeconds);
			AfirmarMj("(defeito injetado: o nocaute do Majin nao solta) os dois continuam presos num Majin caido", DentroDeUmMajin(a) && DentroDeUmMajin(b));
		}
		finally { AbsorcaoMajin.NocauteNaoSoltaDeTeste = false; }

		TickDoMajin(Protocol.TickSeconds);
		AfirmarMj("Majin nocauteado: TODOS saem, no mesmo tique", !DentroDeUmMajin(a) && !DentroDeUmMajin(b) && a.Zone.Equals(majin.Zone) && b.Zone.Equals(majin.Zone));
		AfirmarMj("...e saem NOCAUTEADOS (`if(KO) ... M.KO()`), pelo prazo do nocaute sem relogio do DM", a.Ficha.KO && b.Ficha.KO
				  && Math.Abs(a.Combate.NocauteRestante - MeleeResolver.TetoDoNocaute) < 1, $"KO a={a.Ficha.KO} b={b.Ficha.KO}, resta {a.Combate.NocauteRestante:0}s");
		AfirmarMj("o Majin perde TUDO, o bonus do devorado inclusive", majin.Ficha.majin_absorb_bp == 0 && AbsorvidosPor(majin.Id).Count == 0, $"{majin.Ficha.majin_absorb_bp}");
		AfirmarMj("nenhuma imagem sobrou no mundo", !_players.Values.Any(p => p.PresoGuardado == a.Id || p.PresoGuardado == b.Id));
	}

	// =====================================================================
	// 9. EXPELIR
	// =====================================================================
	private void ExpelirSolta()
	{
		GD.Print("[majin] --- 9. saida 4: EXPELIR (um, e todos) ---");
		(ServerPlayer majin, ServerPlayer a) = CenaMj("expelir");
		ServerPlayer b = ForjarMj("bancada: o outro expelido", majin.Pos + new Vec2(0, ZoneCollision.TileSize), 250_000);
		DerrubarMj(b);
		ApertarAbsorver(majin);
		ApertarAbsorver(majin);

		AbsorvidoPeloMajin? recDoB = AbsorvidosPor(majin.Id).FirstOrDefault(r => r.Quem == b.Id);
		AfirmarMj("(montagem) os dois estao la dentro", DentroDeUmMajin(a) && DentroDeUmMajin(b) && recDoB != null);
		if (recDoB == null) return;

		UsarHabilidade(majin, $"expelir:{recDoB.Numero}");
		AfirmarMj("expelir UM: so ele sai", !DentroDeUmMajin(b) && DentroDeUmMajin(a));
		AfirmarMj("...de pe, ao lado do Majin", !b.Ficha.KO && b.Zone.Equals(majin.Zone) && Vec2.Distance(b.Pos, majin.Pos) <= 3 * ZoneCollision.TileSize);
		AfirmarMj("...e o Majin fica so com o bonus de quem ficou", Math.Abs(majin.Ficha.majin_absorb_bp - AbsorcaoMajin.BonusDeBp(400_000)) < 0.5, $"{majin.Ficha.majin_absorb_bp}");

		UsarHabilidade(majin, $"expelir:{recDoB.Numero}");
		AfirmarMj("expelir de novo quem ja saiu nao faz nada com quem ficou", DentroDeUmMajin(a));

		UsarHabilidade(majin, "expelir");
		AfirmarMj("expelir TODOS: o que restava sai, de pe", !DentroDeUmMajin(a) && !a.Ficha.KO && majin.Ficha.majin_absorb_bp == 0);
	}

	// =====================================================================
	// 10. SAIR DO JOGO, E VOLTAR
	// =====================================================================
	private void SairDoJogoDesfaz()
	{
		GD.Print("[majin] --- 10. saida 5: SAIR DO JOGO (`DoLogoutStuff`) e o login de quem ficou pra tras ---");

		(ServerPlayer majin, ServerPlayer vitima) = CenaMj("o preso sai do jogo");
		ApertarAbsorver(majin);
		DesfazerAAbsorcaoAoSair(vitima);
		AfirmarMj("o PRESO que sai do jogo e solto antes do save: a zona dele ja nao e o bolsao", !DentroDeUmMajin(vitima) && vitima.Zone.Equals(majin.Zone));
		AfirmarMj("...e o Majin perde o que tinha por causa dele", majin.Ficha.majin_absorb_bp == 0 && AbsorvidosPor(majin.Id).Count == 0);

		(ServerPlayer majin2, ServerPlayer vitima2) = CenaMj("o Majin sai do jogo");
		ApertarAbsorver(majin2);
		DesfazerAAbsorcaoAoSair(majin2);
		AfirmarMj("o MAJIN que sai do jogo cospe o JOGADOR que segurava, de pe", !DentroDeUmMajin(vitima2) && !vitima2.Ficha.KO);
		// (dono, 2026-10-23: o NPC devorado fica -- a familia 15; o JOGADOR continua saindo, e o poder dele junto)
		AfirmarMj("...e o poder emprestado DELE nao vai pro disco", majin2.Ficha.majin_absorb_bp == 0 && majin2.Ficha.majin_devorados == null,
				  $"{majin2.Ficha.majin_absorb_bp}, {majin2.Ficha.majin_devorados?.Count ?? 0} devorado(s) na ficha");

		// o servidor caiu com gente dentro: o save diz "interior de um Majin" e "bonus 999"
		ServerPlayer orfao = ForjarMj("bancada: ficou pra tras", PracaDoMajin(), 300_000);
		ZoneList(orfao.Zone.Hash).Remove(orfao);
		orfao.Zone = InteriorDoMajin.De(424242);
		orfao.Ficha.majin_absorb_bp = 999;
		AcordarSemAbsorcao(orfao);
		AfirmarMj("login de quem ficou dentro de um Majin que nao existe mais: acorda em terra firme", !DentroDeUmMajin(orfao), orfao.Zone.ToString());
		// (dono, 2026-10-23) o poder emprestado do login sai da LISTA dos devorados: o numero gravado sozinho e derivado, e nao vale
		AfirmarMj("...e sem poder emprestado: o NUMERO solto no disco (999, sem a lista dos devorados) nao volta",
				  orfao.Ficha.majin_absorb_bp == 0 && AbsorvidosPor(orfao.Id).Count == 0, $"{orfao.Ficha.majin_absorb_bp}");
		ZoneList(orfao.Zone.Hash).Add(orfao);
	}

	// =====================================================================
	// 11. O NPC E DEVORADO
	// =====================================================================
	private void ONpcEhDevorado()
	{
		GD.Print("[majin] --- 11. o NPC e devorado por inteiro: sem bolsao, sem imagem, 10% ate o Majin cair ---");
		Vec2 praca = PracaDoMajin();
		ServerPlayer majin = ForjarMj("bancada: o Majin (devorar)", praca, 1_000_000, majin: true);
		ServerPlayer npc = ForjarMj("bancada: o NPC", praca + new Vec2(ZoneCollision.TileSize, 0), 80_000, pessoa: false);
		npc.Visual.Roupa.Add(new Jandirus.Core.Appearance.PecaDeRoupa("bancada/avental"));
		DerrubarMj(npc);
		foreach (BodyPart p in majin.Combate.Corpo.Partes) p.Vida = p.VidaMax * 0.5;
		majin.Combate.SincronizarVida();
		majin.Ficha.Ki = 1;
		int corposAntes = _players.Count;

		ApertarAbsorver(majin);

		AfirmarMj("o NPC morre (`mobDeath`) e NAO vai pra interior nenhum", npc.Ficha.dead && !DentroDeUmMajin(npc));
		AfirmarMj("nenhuma imagem nasce pra ele", _players.Count == corposAntes && AbsorvidosPor(majin.Id).All(r => r.Guardiao == 0));
		AfirmarMj("o Majin fica com 10% do BP dele", Math.Abs(majin.Ficha.majin_absorb_bp - 8_000) < 0.5, $"{majin.Ficha.majin_absorb_bp}");
		AfirmarMj("...veste a roupa do devorado", VisualVisivel(majin).Roupa.Any(p => p.Caminho == "bancada/avental"));
		AfirmarMj("...se cura (`SpreadHeal(100,1,0)`: os vitais feridos primeiro) e enche o Ki", majin.Ficha.Ki >= majin.Ficha.MaxKi - 1e-6
				  && majin.Combate.Corpo.Partes.Where(p => p.Papel != Vitalidade.Membro).All(p => p.Vida >= p.VidaMax - 1e-6),
				  $"Ki {majin.Ficha.Ki:0.#}/{majin.Ficha.MaxKi:0.#}, vida {majin.Combate.Corpo.Vida():0.#}");

		TickDoMajin(AbsorcaoMajin.SegundosEntreOlhadas);
		AfirmarMj("o bonus do devorado NAO sai sozinho (nao ha imagem pra vencer)", Math.Abs(majin.Ficha.majin_absorb_bp - 8_000) < 0.5);

		// a proxima refeicao troca a roupa
		ServerPlayer outro = ForjarMj("bancada: a refeicao seguinte", praca + new Vec2(0, ZoneCollision.TileSize), 50_000, pessoa: false);
		outro.Visual.Roupa.Add(new Jandirus.Core.Appearance.PecaDeRoupa("bancada/cachecol"));
		DerrubarMj(outro);
		ApertarAbsorver(majin);
		List<Jandirus.Core.Appearance.PecaDeRoupa> veste = VisualVisivel(majin).Roupa;
		AfirmarMj("a refeicao seguinte TROCA a roupa (so a da ultima fica)", veste.Any(p => p.Caminho == "bancada/cachecol") && !veste.Any(p => p.Caminho == "bancada/avental"),
				  string.Join(",", veste.Select(p => p.Caminho)));

		UsarHabilidade(majin, "expelir");
		AfirmarMj("expelir abre mao do poder dos devorados (nao ha quem devolver)", majin.Ficha.majin_absorb_bp == 0 && AbsorvidosPor(majin.Id).Count == 0);

		// ---- O MULTIPLICADOR DO NPC (item 9c do playtest de 2026-10-10): o botao que segura o farm
		AfirmarMj("de fabrica o NPC rende o MESMO que um jogador (multiplicador 1)",
				  AbsorcaoMajin.MultiplicadorDeNpc == 1.0 && AbsorcaoMajin.BonusDeBpDeNpc(60_000) == AbsorcaoMajin.BonusDeBp(60_000));
		double deFabrica = AbsorcaoMajin.MultiplicadorDeNpc;
		AbsorcaoMajin.MultiplicadorDeNpc = 0.5;
		try
		{
			ServerPlayer barato = ForjarMj("bancada: o NPC que rende a metade", praca + new Vec2(-ZoneCollision.TileSize, 0), 60_000, pessoa: false);
			DerrubarMj(barato);
			ApertarAbsorver(majin);
			AfirmarMj("**O MULTIPLICADOR DO NPC E SEPARADO**: em 0,5 o NPC de 60 mil rende 3 mil, e nao 6 mil",
					  barato.Ficha.dead && Math.Abs(majin.Ficha.majin_absorb_bp - 3_000) < 0.5, $"{majin.Ficha.majin_absorb_bp}");
			AfirmarMj("...e o que um JOGADOR absorvido rende nao muda com ele (os 10% inteiros)",
					  AbsorcaoMajin.BonusDeBp(60_000) == 6_000);
			UsarHabilidade(majin, "expelir");
		}
		finally { AbsorcaoMajin.MultiplicadorDeNpc = deFabrica; }

		// ---- A FRASE DO QUE FOI DEVORADO NAO DIZ PODER EM NUMERO SEM SCOUTER (dono, 2026-10-12) ----
		// "(+12.345 de poder ...)" e um decimo do BP da vitima, dito a qualquer um. A regra principal do BP: numero so
		// com medidor (`PoderNaFrase`); sem ele a frase diz a REGRA -- "+10% do poder dele". Tres NPCs, um por leitura
		// (a frase de quem sela um JOGADOR sai da mesma `GanhoDoMajinNaFrase`).
		var bonus = new List<double>();
		var (semScouter, comScouter, comDefeito) = AsTresLeiturasDoPoder(majin, () =>
		{
			ServerPlayer prato = ForjarMj($"bancada: o prato {bonus.Count + 1}", praca + new Vec2(ZoneCollision.TileSize, 0),
										  123_450 + bonus.Count * 10, pessoa: false);
			DerrubarMj(prato);
			double antes = majin.Ficha.majin_absorb_bp;
			ApertarAbsorver(majin);
			bonus.Add(majin.Ficha.majin_absorb_bp - antes);
		});
		UsarHabilidade(majin, "expelir");
		AfirmarMj("SEM scouter, devorar diz '+10% do poder dele' -- e nao o bonus em numero",
				  bonus.Count == 3 && bonus[0] > 1000 && Disse(semScouter, "10% do poder dele") && !TrazOPoder(semScouter, bonus[0]),
				  Ultimos(semScouter));
		AfirmarMj("COM o scouter ligado, a mesma frase traz o numero", bonus.Count == 3 && TrazOPoder(comScouter, bonus[1]), Ultimos(comScouter));
		AfirmarMj("(defeito injetado: o numero sem medidor) sem scouter o numero volta -- a regua de cima reprovaria",
				  bonus.Count == 3 && TrazOPoder(comDefeito, bonus[2]), Ultimos(comDefeito));
	}

	// =====================================================================
	// 12. QUEM VIU
	// =====================================================================
	private void QuemViuSeEnfurece()
	{
		GD.Print("[majin] --- 12. quem viu o amigo ser absorvido reage como se o tivesse visto morrer ---");
		(ServerPlayer majin, ServerPlayer vitima) = CenaMj("luto");
		ServerPlayer amigo = ForjarMj("bancada: o amigo", vitima.Pos + new Vec2(3 * ZoneCollision.TileSize, 0), 200_000);
		ServerPlayer estranho = ForjarMj("bancada: o estranho", vitima.Pos + new Vec2(0, 3 * ZoneCollision.TileSize), 200_000);
		// AMIGO E QUEM DECLAROU (a afinidade automatica saiu em 2026-10-10): ver `DeclararDeTeste`.
		DeclararDeTeste(amigo, vitima, Jandirus.Core.Social.Relacao.Bom);
		// O MAJIN TAMBEM DECLAROU A VITIMA AMIGA, e mesmo assim nao se enfurece com o proprio gesto (`A == src`)
		DeclararDeTeste(majin, vitima, Jandirus.Core.Social.Relacao.Bom);
		// O ESTRANHO CONHECE A VITIMA E NAO DISSE NADA DELA: conhecer nao e gostar, e so a declaracao enfurece
		DeclararDeTeste(estranho, vitima, Jandirus.Core.Social.Relacao.Nenhuma);

		long agora = NowMs();
		ApertarAbsorver(majin);
		AfirmarMj("o AMIGO que viu entra em furia extrema (`Do_Anger_Stuff(1)`)", amigo.FuriaExtremaAte > agora);
		AfirmarMj("...o estranho, nao", estranho.FuriaExtremaAte <= agora);
		AfirmarMj("...e o Majin tambem nao (quem absorve nao se enfurece com o proprio gesto)", majin.FuriaExtremaAte <= agora);
		AfirmarMj("a lista de afeto e a da absorcao: quem DECLAROU a vitima amiga (`Good`/`Very Good`/`Love`; sem `Rival/Good`)",
				  amigo.Social.LutoPorAbsorcao(vitima.Assinatura) && !estranho.Social.LutoPorAbsorcao(vitima.Assinatura)
				  && !Jandirus.Core.Social.Convivio.EnfurecePorAbsorcao(Jandirus.Core.Social.Relacao.RivalBom));
	}

	// =====================================================================
	// 13. NAO HA ATALHO PRA FORA
	// =====================================================================
	private void NaoHaAtalhoPraFora()
	{
		GD.Print("[majin] --- 13. de dentro nao se sai por atalho, e o Majin dentro de outro cospe na Terra ---");
		(ServerPlayer majin, ServerPlayer vitima) = CenaMj("atalho");
		ApertarAbsorver(majin);

		AfirmarMj("o prisioneiro nao salta de planeta la de dentro", !PodeSaltarDePlaneta(vitima, out string porque) && porque.Contains("imagem"), porque);
		AfirmarMj("...e do lado de fora o mesmo corpo poderia", PodeSaltarDePlaneta(majin, out _));

		// voando alto, o passo contra a parede e recusado pela mesma pergunta que o servidor faz
		ZoneCollision col = MapaDaZonaOuCatalogo(vitima.Zone)!;
		AfirmarMj("a zona do prisioneiro resolve pra planta do bolsao no funil da colisao (a copia deste Majin, tirada dela)", col.SaiuDe(InteriorDoMajin.Planta().Colisao));
		AfirmarMj("voando acima do cenario, a parede do bolsao continua parede", col.Bloqueia(0, 10, Voo.ModoNaAltura(Voo.AlturaMaxima, ModoDeTravessia.Voando)));

		// o Majin que esta dentro de OUTRO Majin cospe no meio da Terra (`majin_safe_release_turf`)
		ZoneList(majin.Zone.Hash).Remove(majin);
		majin.Zone = InteriorDoMajin.De(777);
		ZoneList(majin.Zone.Hash).Add(majin);
		(ZoneKey zona, Vec2 pos) = OndeOMajinCospe(majin);
		int tx = (int)MathF.Floor(pos.X / 32), ty = (int)MathF.Floor(pos.Y / 32);
		AfirmarMj("Majin dentro de um bolsao: quem ele solta cai no meio da Terra, nunca num bolsao", zona.Equals(SpawnZone) && !InteriorDoMajin.EhOInterior(zona)
				  && tx is >= 230 and <= 270 && ty is >= 230 and <= 270, $"{zona} celula ({tx},{ty})");
		UsarHabilidade(majin, "expelir");
		AfirmarMj("...e e pra la que o prisioneiro dele vai", vitima.Zone.Equals(SpawnZone), vitima.Zone.ToString());
	}

	// =====================================================================
	// 14. SOBRE A AGUA
	// =====================================================================
	private void SobreAAguaCaiNaMargem()
	{
		GD.Print("[majin] --- 14. Majin sobre a AGUA: quem sai dele cai no chao seco mais proximo, e nao no mar ---");
		if (_mjMapa is not { } mapa) return;

		// um trecho de mar aberto: 5x5 de agua sem parede
		(int X, int Y)? mar = null;
		for (int y = 60; y < 240 && mar == null; y++)
			for (int x = 8; x < 240 && mar == null; x++)
			{
				bool soAgua = true;
				for (int dy = -2; dy <= 2 && soAgua; dy++)
					for (int dx = -2; dx <= 2 && soAgua; dx++)
						soAgua &= mapa.EhAgua(x + dx, y + dy) && !mapa.BlockedCell(x + dx, y + dy);
				if (soAgua) mar = (x, y);
			}
		AfirmarMj("(montagem) ha um trecho de mar aberto no mapa da bancada", mar != null);
		if (mar == null) return;

		Vec2 noMar = mapa.CentroDaCelula(mar.Value.X, mar.Value.Y);
		ServerPlayer majin = ForjarMj("bancada: o Majin (no mar)", noMar, 1_000_000, majin: true);
		ServerPlayer vitima = ForjarMj("bancada: a vitima (no mar)", noMar + new Vec2(ZoneCollision.TileSize, 0), 400_000);
		DerrubarMj(vitima);
		ApertarAbsorver(majin);
		AfirmarMj("(montagem) a vitima foi absorvida com os dois sobre a agua", DentroDeUmMajin(vitima));

		Vec2 aFrente = majin.Pos + MeleeArea.Frente(majin.Facing) * ZoneCollision.TileSize;
		Vec2 margem = mapa.PontoLivrePerto(aFrente);
		UsarHabilidade(majin, "expelir");

		int cx = (int)MathF.Floor(vitima.Pos.X / ZoneCollision.TileSize), cy = (int)MathF.Floor(vitima.Pos.Y / ZoneCollision.TileSize);
		AfirmarMj("a frente do Majin e agua, e quem ele solta NAO cai no mar: cai em chao que serve a um corpo a pe",
				  !DentroDeUmMajin(vitima) && mapa.EhAguaEm(aFrente) && mapa.ServeDeChao(cx, cy) && !mapa.EhAgua(cx, cy), $"celula ({cx},{cy})");
		AfirmarMj("...o mais proximo da frente dele (a rede de todo pouso do port, `PontoLivrePerto`)", Vec2.Distance(vitima.Pos, margem) < 0.5f,
				  $"caiu a {Vec2.Distance(vitima.Pos, margem):0} px do ponto esperado, a {Vec2.Distance(vitima.Pos, majin.Pos) / ZoneCollision.TileSize:0.#} tiles do Majin");
	}

	// =====================================================================
	// 15. O NPC DEVORADO FICA AO SAIR DO JOGO (dono, 2026-10-23)
	// =====================================================================
	/// <summary>
	/// O dono: *"bp de majin absorvido de npcs n saem ao sair do jogo mais, players tao reclamando mt disso, player ainda sai ao sair do
	/// jogo"* -- e a decisao: o NPC devorado FICA dentro depois de sair do jogo (o poder dele e a linha do menu de expelir), o JOGADOR
	/// absorvido continua sendo cuspido na saida, e o nocaute e o Expelir tiram tudo como sempre.
	///
	/// PELO CAMINHO DE PRODUCAO: o verb de absorver (dois NPC devorados e um jogador selado); a saida do jogo (o
	/// `DesfazerAAbsorcaoAoSair` que o `Drop` chama antes do save); o DISCO -- o que o `Persistir` grava (`AccountStore.DeJogador` com a
	/// `FichaSemOsBuffs`) num `AccountStore` de verdade, numa pasta temporaria, e de volta; o login na ordem do `Entrar` (`ParaJogador`, a
	/// zona do save, o `AcordarSemAbsorcao` ANTES de o corpo entrar no mundo); e as duas portas que continuam tirando tudo, o Expelir
	/// (`UsarHabilidade`) e o nocaute (`TickDoMajin`). E o salvamento AUTOMATICO, sem a saida -- o servidor que cai no meio da sessao.
	/// Os codigos "15a."... sao os que o ciclo de contraprova procura.
	/// </summary>
	private void ONpcDevoradoFicaAoSair()
	{
		GD.Print("[majin] --- 15. sair do jogo com NPC devorado dentro: o jogador sai, o NPC FICA e volta no login (dono, 2026-10-23) ---");
		const double BpDoNpc1 = 80_000, BpDoNpc2 = 50_000, BpDoJogador = 400_000;
		double bonusDosNpc = AbsorcaoMajin.BonusDeBpDeNpc(BpDoNpc1) + AbsorcaoMajin.BonusDeBpDeNpc(BpDoNpc2);
		double bonusDoJogador = AbsorcaoMajin.BonusDeBp(BpDoJogador);
		string pasta = Path.Combine(Path.GetTempPath(), "jandirus_majinnpc_" + Guid.NewGuid().ToString("N"));
		var loja = new AccountStore(pasta);

		// UM MAJIN COM DOIS NPC DEVORADOS E UM JOGADOR SELADO, um de cada vez (so o caido e alvo), pelo verb de producao.
		(ServerPlayer Majin, ServerPlayer Jogador, List<string> Nomes) Cena(string rotulo)
		{
			Vec2 praca = PracaDoMajin();
			ServerPlayer majin = ForjarMj($"bancada: o Majin ({rotulo})", praca, 1_000_000, majin: true);
			ServerPlayer npc1 = ForjarMj($"bancada: o 1o devorado ({rotulo})", praca + new Vec2(ZoneCollision.TileSize, 0), BpDoNpc1, pessoa: false);
			ServerPlayer npc2 = ForjarMj($"bancada: o 2o devorado ({rotulo})", praca + new Vec2(-ZoneCollision.TileSize, 0), BpDoNpc2, pessoa: false);
			ServerPlayer jogador = ForjarMj($"bancada: o jogador selado ({rotulo})", praca + new Vec2(0, ZoneCollision.TileSize), BpDoJogador);
			DerrubarMj(npc1);
			ApertarAbsorver(majin);
			DerrubarMj(npc2);
			ApertarAbsorver(majin);
			DerrubarMj(jogador);
			ApertarAbsorver(majin);
			return (majin, jogador, [.. AbsorvidosPor(majin.Id).Where(r => r.Quem == 0).Select(r => r.Nome)]);
		}

		// O QUE O `Persistir` GRAVA: a ficha sem os buffs, numa conta de verdade.
		void Gravar(ServerPlayer corpo)
		{
			CharacterSave salvo = AccountStore.DeJogador(corpo, NowMs());
			salvo.Ficha = FichaSemOsBuffs(corpo);
			var conta = new AccountSave { Conta = corpo.Conta };
			conta.Slots[0] = salvo;
			loja.Gravar(conta);
		}

		// O FIM DO `Drop`: o corpo sai do mundo (o `Persistir` ja aconteceu).
		void SairDoMundo(ServerPlayer corpo)
		{
			_players.Remove(corpo.Id);
			ZoneList(corpo.Zone.Hash).Remove(corpo);
			_dentroDoMajin.Remove(corpo.Id);
		}

		// O LOGIN, na ordem do `Entrar`: o save vira corpo (`ParaJogador`, com um id NOVO), a zona sai do save, o `AcordarSemAbsorcao`
		// ANTES de o corpo entrar no mundo, e o corpo no mundo (`PorNoMundo`: o `PrepararCombate` e as listas).
		ServerPlayer? Logar(string conta)
		{
			CharacterSave? volta = loja.Carregar(conta)?.Slots[0];
			if (volta == null) return null;
			var novo = new ServerPlayer
			{
				Id = IdBaseDoMajinDeTeste + _mjCorpos++, Peer = null, Conta = conta, Slot = 0,
				Livro = new Jandirus.Core.Skills.SkillBook(),
			};
			AccountStore.ParaJogador(volta, novo);
			novo.Zone = new ZoneKey(volta.ZonaTipo, volta.Zona, volta.ZonaSeed);
			AcordarSemAbsorcao(novo);
			PorNoMundo(novo);
			novo.Ficha.Tick(agoraMs: NowMs());
			return novo;
		}

		// AS DUAS REGUAS DA FAMILIA, as mesmas pro jogo e pro defeito injetado.
		static bool FicaramNaFicha(ServerPlayer m, List<string> nomes, double bonus) =>
			m.Ficha.majin_devorados is { } l && l.Select(d => d.Nome).SequenceEqual(nomes)
			&& Math.Abs(m.Ficha.majin_absorb_bp - bonus) < 0.5;
		bool VoltaramNoLogin(ServerPlayer? m, List<string> nomes, double bonus) =>
			m != null && AbsorvidosPor(m.Id) is { } recs && recs.Count == nomes.Count && recs.All(r => r.Quem == 0 && r.Guardiao == 0)
			&& recs.Select(r => r.Nome).SequenceEqual(nomes) && Math.Abs(m.Ficha.majin_absorb_bp - bonus) < 0.5;
		string Estado(ServerPlayer? m) => m == null ? "o disco nao devolveu nada"
			: $"registros [{string.Join(", ", AbsorvidosPor(m.Id).Select(r => $"{r.Nome}{(r.Quem == 0 ? "" : " (jogador)")}"))}], "
			  + $"emprestado {m.Ficha.majin_absorb_bp:0}, ficha [{string.Join(", ", m.Ficha.majin_devorados?.Select(d => $"{d.Nome}={d.BonusDeBp:0}") ?? [])}]";

		try
		{
			// ---- 15a) a montagem, e a ficha que ja acompanha o registro no meio da sessao ----
			(ServerPlayer majin, ServerPlayer jogador, List<string> nomes) = Cena("relog");
			AfirmarMj("15a. (montagem) dois NPC devorados e um jogador selado: tres registros, e os tres bonus somados",
					  nomes.Count == 2 && AbsorvidosPor(majin.Id).Count == 3 && DentroDeUmMajin(jogador)
					  && Math.Abs(majin.Ficha.majin_absorb_bp - (bonusDosNpc + bonusDoJogador)) < 0.5, Estado(majin));
			AfirmarMj("15a. a FICHA (o que vai pro disco) ja leva os dois devorados, na ordem em que entraram -- e so eles (o jogador nao)",
					  majin.Ficha.majin_devorados is { Count: 2 } f && f.Select(d => d.Nome).SequenceEqual(nomes)
					  && Math.Abs(DevoradoPeloMajin.Soma(f) - bonusDosNpc) < 0.5, Estado(majin));

			// ---- 15b) o SERVIDOR QUE CAI no meio da sessao: o salvamento automatico, sem a saida ----
			Gravar(majin);
			ServerPlayer? daQueda = Logar(majin.Conta);
			AfirmarMj("15b. **O SERVIDOR QUE CAI NO MEIO DA SESSAO**: o salvamento automatico ja levava os dois devorados, e o login os devolve "
					  + "com o poder DELES -- o do jogador que estava dentro (gravado no numero) nao volta",
					  VoltaramNoLogin(daQueda, nomes, bonusDosNpc), Estado(daQueda));
			if (daQueda != null) SairDoMundo(daQueda);

			// ---- 15c) A SAIDA: o jogador e cuspido, os NPC ficam ----
			int idDaImagem = ImagemDe(majin, jogador)?.Id ?? 0;
			DesfazerAAbsorcaoAoSair(majin);
			AfirmarMj("15c. o JOGADOR selado e cuspido na saida do Majin, de pe e ao lado dele (a regra de sempre), e a imagem dele some",
					  !DentroDeUmMajin(jogador) && jogador.Zone.Equals(majin.Zone) && !jogador.Ficha.KO && !_players.ContainsKey(idDaImagem),
					  $"{jogador.Zone}, KO {jogador.Ficha.KO}");
			AfirmarMj("15c. **OS NPC DEVORADOS FICAM** (dono, 2026-10-23): a ficha os leva pro disco, e o poder emprestado e so o deles",
					  FicaramNaFicha(majin, nomes, bonusDosNpc), Estado(majin));
			AfirmarMj("15c. ...e o registro da SESSAO sai com ela (o id de sessao nao volta: quem volta e a lista da ficha)",
					  AbsorvidosPor(majin.Id).Count == 0);

			// ---- 15d) o disco, e o login ----
			Gravar(majin);
			SairDoMundo(majin);
			ServerPlayer? volta = Logar(majin.Conta);
			AfirmarMj("15d. **O LOGIN DEVOLVE OS DOIS DEVORADOS**: dois registros de NPC (sem imagem), com os nomes de antes, e o poder deles de volta",
					  VoltaramNoLogin(volta, nomes, bonusDosNpc), Estado(volta));
			if (volta == null) return;
			volta.Ficha.PowerLevel();
			double com = volta.Ficha.expressedBP;
			volta.Ficha.majin_absorb_bp = 0;
			volta.Ficha.PowerLevel();
			double sem = volta.Ficha.expressedBP;
			volta.Ficha.majin_absorb_bp = bonusDosNpc;
			volta.Ficha.PowerLevel();
			// (a soma entra na base junto de outras somas da raca: a regua pede ao menos METADE do que o bonus sozinho daria)
			AfirmarMj("15d. ...e ele ENTRA NO PODER EXPRESSO, somado na base, como na sessao",
					  sem > 0 && com > sem * (1 + 0.5 * bonusDosNpc / volta.Ficha.BP),
					  $"expresso {sem:0} sem o emprestado, {com:0} com ({com / Math.Max(sem, 1):0.####}x; o bonus sozinho daria {(volta.Ficha.BP + bonusDosNpc) / volta.Ficha.BP:0.####}x)");

			// A LISTA DE QUEM ESTA DENTRO SAI PRO CLIENTE NO LOGIN: os botoes de expelir (o `Entrar` a chama depois do `JoinAccepted`, e a 16d
			// da `--sagamajinteste` confere esse lugar no fonte; o robo `--diagsagamajin` ve o botao depois do relog de verdade)
			EscutaDaListaDoMajin = [];
			try
			{
				ListaDoMajinNoLogin(volta);
				bool saiu = EscutaDaListaDoMajin.Contains((volta.Id, nomes.Count));
				EscutaDaListaDoMajin.Clear();
				ListaDoMajinCaladaNoLoginDeTeste = true;
				try { ListaDoMajinNoLogin(volta); }
				finally { ListaDoMajinCaladaNoLoginDeTeste = false; }
				AfirmarMj("15d. ...e a LISTA de quem esta dentro sai pro cliente no login (os dois devorados: os botoes de expelir)", saiu,
						  $"{EscutaDaListaDoMajin.Count} lista(s) com o defeito");
				AfirmarMj("15d. (defeito injetado: o login calado) a lista nao sai -- o Majin ficaria sem os botoes: a regua de cima REPROVA",
						  EscutaDaListaDoMajin.Count == 0);
			}
			finally { EscutaDaListaDoMajin = null; }

			// o mesmo save, pelo login de antes: e a regua de cima que reprova
			LoginSemDevoradosDeTeste = true;
			ServerPlayer? deAntes;
			try { deAntes = Logar(majin.Conta); }
			finally { LoginSemDevoradosDeTeste = false; }
			AfirmarMj("15d. (defeito injetado: o login de antes) o MESMO save volta sem ninguem dentro e sem o poder -- a regua de cima REPROVA",
					  deAntes != null && !VoltaramNoLogin(deAntes, nomes, bonusDosNpc) && AbsorvidosPor(deAntes.Id).Count == 0
					  && deAntes.Ficha.majin_absorb_bp == 0, Estado(deAntes));
			if (deAntes != null) SairDoMundo(deAntes);

			// ---- 15e) o EXPELIR e o NOCAUTE continuam tirando, e a ficha acompanha ----
			AbsorvidoPeloMajin? primeiro = AbsorvidosPor(volta.Id).FirstOrDefault();
			UsarHabilidade(volta, $"expelir:{primeiro?.Numero ?? -1}");
			AfirmarMj("15e. EXPELIR um devorado que voltou do disco: o poder dele sai, fica o do outro -- e a ficha passa a levar so o outro",
					  primeiro != null && AbsorvidosPor(volta.Id).Count == 1 && FicaramNaFicha(volta, [nomes[1]], AbsorcaoMajin.BonusDeBpDeNpc(BpDoNpc2)),
					  Estado(volta));
			DerrubarMj(volta);
			TickDoMajin(Protocol.TickSeconds);
			AfirmarMj("15e. o NOCAUTE tira o que sobrou, como sempre: nenhum registro, nenhum poder emprestado, e a ficha vazia",
					  AbsorvidosPor(volta.Id).Count == 0 && volta.Ficha.majin_absorb_bp == 0 && volta.Ficha.majin_devorados == null, Estado(volta));
			Gravar(volta);
			SairDoMundo(volta);
			ServerPlayer? vazio = Logar(majin.Conta);
			AfirmarMj("15e. ...e relogar depois do nocaute nao traz ninguem de volta",
					  vazio != null && AbsorvidosPor(vazio.Id).Count == 0 && vazio.Ficha.majin_absorb_bp == 0, Estado(vazio));
			if (vazio != null) SairDoMundo(vazio);

			// ---- 15f) os defeitos da saida e da ficha, cada um numa cena propria ----
			(ServerPlayer m2, _, List<string> nomes2) = Cena("a saida de antes");
			SairCospeOsDevoradosDeTeste = true;
			try { DesfazerAAbsorcaoAoSair(m2); }
			finally { SairCospeOsDevoradosDeTeste = false; }
			AfirmarMj("15f. (defeito injetado: a saida de antes) o Majin sai sem os devorados na ficha e sem o poder deles -- a regua da 15c REPROVA",
					  !FicaramNaFicha(m2, nomes2, bonusDosNpc) && m2.Ficha.majin_devorados == null && m2.Ficha.majin_absorb_bp == 0, Estado(m2));

			ServerPlayer m3;
			List<string> nomes3;
			DevoradosSoNaSessaoDeTeste = true;
			try
			{
				(m3, _, nomes3) = Cena("a lista so na sessao");
				Gravar(m3);
			}
			finally { DevoradosSoNaSessaoDeTeste = false; }
			ServerPlayer? daQueda3 = Logar(m3.Conta);
			AfirmarMj("15f. (defeito injetado: a lista so na sessao) o salvamento automatico nao leva ninguem, e o login da queda volta vazio -- a regua da 15b REPROVA",
					  nomes3.Count == 2 && !VoltaramNoLogin(daQueda3, nomes3, bonusDosNpc) && daQueda3 != null && AbsorvidosPor(daQueda3.Id).Count == 0,
					  Estado(daQueda3));
			if (daQueda3 != null) SairDoMundo(daQueda3);
			UsarHabilidade(m3, "expelir");

			// ---- 15g) a VAGA RECICLADA nao herda (controle: a lista mora na ficha do personagem) ----
			(ServerPlayer m4, _, List<string> nomes4) = Cena("a vaga que recicla");
			DesfazerAAbsorcaoAoSair(m4);
			Gravar(m4);
			SairDoMundo(m4);
			AfirmarMj("15g. (montagem) o personagem que deixa a vaga foi gravado com os dois devorados",
					  loja.Carregar(m4.Conta)?.Slots[0]?.Ficha.majin_devorados?.Select(d => d.Nome).SequenceEqual(nomes4) == true);
			PurgarAssinatura(ServerPlayer.AssinaturaDe(m4.Conta, 0));
			ServerPlayer herdeiro = ForjarMj("bancada: o novo da vaga", PracaDoMajin(), 1_000, majin: true);
			herdeiro.Conta = m4.Conta;
			herdeiro.Ficha = Nascer(new Jandirus.Core.Races.CharacterDraft { Name = herdeiro.Name, Race = "Majin", Age = 18 }, herdeiro.Name);
			Gravar(herdeiro);
			SairDoMundo(herdeiro);
			ServerPlayer? novoDaVaga = Logar(m4.Conta);
			AfirmarMj("15g. (controle) A VAGA RECICLADA NAO HERDA: o personagem novo da mesma conta e vaga (a ficha do nascimento) entra sem ninguem dentro "
					  + "e sem poder emprestado -- os devorados eram do personagem que saiu",
					  novoDaVaga != null && AbsorvidosPor(novoDaVaga.Id).Count == 0 && novoDaVaga.Ficha.majin_absorb_bp == 0
					  && novoDaVaga.Ficha.majin_devorados == null, Estado(novoDaVaga));
		}
		finally
		{
			SairCospeOsDevoradosDeTeste = LoginSemDevoradosDeTeste = DevoradosSoNaSessaoDeTeste = ListaDoMajinCaladaNoLoginDeTeste = false;
			EscutaDaListaDoMajin = null;
			try { if (Directory.Exists(pasta)) Directory.Delete(pasta, recursive: true); }
			catch (IOException) { }
		}
	}

	// =====================================================================
	// 16. O TETO DE 3X E A DIGESTAO DO NPC (2026-12-09, o pedido 343)
	// =====================================================================
	/// <summary>
	/// (2026-12-09, o pedido 343) O TETO E A DIGESTAO, pelo verb de producao (`UsarHabilidade`). O dono: *"se o npc ou jogador for mt mais
	/// forte (acima de 3x o bp base) vc n consegue absorver ele, o jogo diz q ele escapa automaticamente de vc ao tentar absorver"* e *"se o
	/// npc for 1x a 3x seu bp base e vc absorver ele, o cooldown e de 1 hora pra absorver outro npc ... se ele for mais fraco vai caindo de
	/// forma linear ate o cooldown de 2 minutos q seria o piso, absorver player n tem cooldown"*. A espera anda pelo relogio de teste (o
	/// `AdiantoDoRelogioDeTeste`, devolvido no fim) e vai pro disco como na familia 15; a dica do botao e a do cliente de verdade
	/// (`Habilidades.Montar`, com a posse de teste), e o menu volta como estava.
	/// </summary>
	private void AEscapadaEADigestao()
	{
		GD.Print("[majin] --- 16. o teto de 3x e a digestao do NPC (o pedido 343) ---");
		const double BpDoMajin = 1_000_000;
		const int T = ZoneCollision.TileSize;
		long andou = 0;   // o que a familia adiantou no relogio de teste: volta no fim
		string pasta = Path.Combine(Path.GetTempPath(), "jandirus_majindigestao_" + Guid.NewGuid().ToString("N"));
		List<Jandirus.Client.Verbo> verbosAntes = [.. Jandirus.Client.Verbos.Todos];
		Jandirus.Core.Verbos.IPosse? posseAntes = Jandirus.Client.PosseDoCliente.DeTeste;
		Vec2[] lados = [new(T, 0), new(-T, 0), new(0, T), new(0, -T), new(T, T), new(-T, T), new(T, -T), new(-T, -T)];
		var caidos = new List<ServerPlayer>();

		// UM CAIDO NOVO ao lado deste Majin, com o alvo marcado nele -- os caidos de antes se levantam: so o novo e alvo
		ServerPlayer Caido(ServerPlayer m, string nome, double bp, bool pessoa)
		{
			foreach (ServerPlayer c in caidos)
				if (c.Ficha.KO && !c.Ficha.dead) c.Combate?.Levantar();
			ServerPlayer novo = ForjarMj($"bancada: {nome} (digestao)", m.Pos + lados[caidos.Count % lados.Length], bp, pessoa: pessoa);
			caidos.Add(novo);
			DerrubarMj(novo);
			m.AlvoId = novo.Id;
			return novo;
		}
		// O APERTO vence so a recarga de 2 s: a digestao e o que esta familia mede
		List<string> Apertar(ServerPlayer m)
		{
			_prontoAbsorver.Remove(m.Id);
			return Ouvir(() => UsarHabilidade(m, "absorver"));
		}
		// DEVORADO: morto e fora de qualquer interior (a regua da familia 11)
		bool Devorado(ServerPlayer npc) => npc.Ficha.dead && !DentroDeUmMajin(npc);
		// A DICA DO BOTAO como o cliente a monta pra esta posse (a raca e as tecnicas)
		string Dica(string raca, string chave, params string[] tecnicas)
		{
			var posse = new Jandirus.Core.Verbos.PosseEscrita { Raca = raca };
			foreach (string tecnica in tecnicas) posse.Tecnicas.Add(tecnica);
			Jandirus.Client.PosseDoCliente.DeTeste = posse;
			Jandirus.Client.Habilidades.Montar(raca);
			return Jandirus.Client.Verbos.Todos.FirstOrDefault(v => v.Chave == chave)?.Descricao ?? "";
		}
		string Comeco(string s) => s[..Math.Min(48, s.Length)].Replace("\n", " ");

		try
		{
			// ---- 16a. o teto e MAIS de 3x: exatamente 3x ainda se absorve
			AfirmarMj("16a. (o pedido 343) **O TETO E MAIS DE 3X O PODER BASE**: 3 milhoes contra 1 milhao ainda se absorve; um a mais escapa",
					  !AbsorcaoMajin.Escapa(3 * BpDoMajin, BpDoMajin) && AbsorcaoMajin.Escapa(3 * BpDoMajin + 1, BpDoMajin),
					  $"3x escapa {AbsorcaoMajin.Escapa(3 * BpDoMajin, BpDoMajin)}; 3x+1 escapa {AbsorcaoMajin.Escapa(3 * BpDoMajin + 1, BpDoMajin)}");

			// ---- 16b. a curva: 1 hora de 1x pra cima; abaixo, 60 min x a razao, com o piso de 2 min
			(double Npc, long Ms)[] curva = [(1_000_000, 3_600_000), (3_000_000, 3_600_000), (500_000, 1_800_000), (50_000, 180_000), (10_000, 120_000)];
			AfirmarMj("16b. (o pedido 343) **A DIGESTAO VAI DE 2 MINUTOS A 1 HORA**: 1x e 3x o poder base, 1 hora; 0,5x, 30 min; 0,05x, 3 min; "
					  + "0,01x, o piso de 2 min",
					  curva.All(c => AbsorcaoMajin.DigestaoDoNpcMs(c.Npc, BpDoMajin) == c.Ms),
					  string.Join(", ", curva.Select(c => $"{c.Npc:0} -> {AbsorcaoMajin.DigestaoDoNpcMs(c.Npc, BpDoMajin)} ms")));

			ServerPlayer majin = ForjarMj("bancada: o Majin (digestao)", PracaDoMajin(), BpDoMajin, majin: true);

			// ---- 16c. o NPC com mais de 3x escapa: fica caido e vivo, nada entra no Majin e a digestao nao arma
			double emprestadoAntes = majin.Ficha.majin_absorb_bp;
			ServerPlayer forteNpc = Caido(majin, "o NPC forte demais", 3.5 * BpDoMajin, pessoa: false);
			List<string> falas = Apertar(majin);
			AfirmarMj("16c. (o pedido 343) **O NPC COM MAIS DE 3X O PODER BASE ESCAPA SOZINHO**: 3,5 milhoes contra 1 milhao -- ele continua "
					  + "caido e vivo, nada entra no Majin, a digestao nao arma e o Majin le que ele escapou",
					  forteNpc.Ficha.KO && !forteNpc.Ficha.dead && !DentroDeUmMajin(forteNpc) && majin.Ficha.majin_absorb_bp == emprestadoAntes
					  && majin.Ficha.majin_digestao_ate == 0 && Disse(falas, "escapa sozinho"),
					  $"KO {forteNpc.Ficha.KO}; morto {forteNpc.Ficha.dead}; emprestado {majin.Ficha.majin_absorb_bp:0}; "
					  + $"digestao {majin.Ficha.majin_digestao_ate}; {Ultimos(falas)}");

			// ---- 16d. o JOGADOR com mais de 3x tambem escapa -- e ele le que escapou
			ServerPlayer fortePessoa = Caido(majin, "o jogador forte demais", 3.5 * BpDoMajin, pessoa: true);
			falas = Apertar(majin);
			AfirmarMj("16d. (o pedido 343) **O JOGADOR COM MAIS DE 3X TAMBEM ESCAPA**: ele nao vai pro interior, continua caido e vivo, e os "
					  + "dois leem a escapada (o Majin e a vitima)",
					  !AbsorvidosPor(majin.Id).Any(r => r.Quem == fortePessoa.Id) && !DentroDeUmMajin(fortePessoa) && fortePessoa.Ficha.KO
					  && !fortePessoa.Ficha.dead && Disse(falas, "forte demais pra ser absorvido") && Disse(falas, "tenta te absorver"),
					  $"dentro {DentroDeUmMajin(fortePessoa)}; KO {fortePessoa.Ficha.KO}; {Ultimos(falas)}");

			// ---- 16e. CONTRA-EXEMPLO do teto: o NPC com EXATAMENTE 3x e devorado -- e a digestao arma em 1 hora
			emprestadoAntes = majin.Ficha.majin_absorb_bp;
			ServerPlayer noTeto = Caido(majin, "o NPC no teto", 3 * BpDoMajin, pessoa: false);
			long antesDoBanquete = NowMs();
			falas = Apertar(majin);
			long digestao = majin.Ficha.majin_digestao_ate;
			AfirmarMj("16e. (o pedido 343) CONTRA-EXEMPLO: o NPC com EXATAMENTE 3x o poder base e devorado (o bonus de sempre entra no Majin) "
					  + "-- e a digestao arma em 1 hora (de 1x pra cima, o teto da espera)",
					  Devorado(noTeto) && Math.Abs(majin.Ficha.majin_absorb_bp - emprestadoAntes - AbsorcaoMajin.BonusDeBpDeNpc(3 * BpDoMajin)) < 0.5
					  && Math.Abs(digestao - (antesDoBanquete + AbsorcaoMajin.DigestaoMaximaMs)) <= 2000,
					  $"devorado {Devorado(noTeto)}; emprestado {emprestadoAntes:0} -> {majin.Ficha.majin_absorb_bp:0}; "
					  + $"digestao em {(digestao - antesDoBanquete) / 1000} s; {Ultimos(falas)}");

			// ---- 16f. DIGERINDO, outro NPC espera: o fraco de 10 mil fica caido e vivo, e o Majin le quantos minutos faltam
			emprestadoAntes = majin.Ficha.majin_absorb_bp;
			ServerPlayer naFila = Caido(majin, "o NPC na fila", 10_000, pessoa: false);
			falas = Apertar(majin);
			AfirmarMj("16f. (o pedido 343) **DIGERINDO, O OUTRO NPC ESPERA**: com a hora de digestao armada, o NPC de 10 mil continua caido e "
					  + "vivo, nada entra e a digestao nao muda -- e o Majin le que ainda digere, com os 60 min que faltam",
					  naFila.Ficha.KO && !naFila.Ficha.dead && majin.Ficha.majin_absorb_bp == emprestadoAntes
					  && majin.Ficha.majin_digestao_ate == digestao && Disse(falas, "digerindo") && Disse(falas, "mais 60 min"),
					  $"KO {naFila.Ficha.KO}; morto {naFila.Ficha.dead}; digestao {majin.Ficha.majin_digestao_ate - digestao:+0;-0;0} ms; "
					  + Ultimos(falas));

			// ---- 16g. ...e o JOGADOR nao espera: selado na hora, com a digestao do NPC intacta
			ServerPlayer gente = Caido(majin, "o jogador que nao espera", 400_000, pessoa: true);
			falas = Apertar(majin);
			bool selou = AbsorvidosPor(majin.Id).Any(r => r.Quem == gente.Id) && DentroDeUmMajin(gente);
			AfirmarMj("16g. (o pedido 343) **ABSORVER UM JOGADOR NAO ESPERA A DIGESTAO**: com a hora armada, o jogador de 400 mil e selado na "
					  + "hora -- e a digestao do NPC continua a mesma",
					  selou && majin.Ficha.majin_digestao_ate == digestao,
					  $"selado {selou}; digestao {majin.Ficha.majin_digestao_ate - digestao:+0;-0;0} ms; {Ultimos(falas)}");
			CuspirTodosDoMajin(majin.Id, "");

			// ---- 16h. a espera ACABA: um segundo antes do fim ainda falta 1 min; passado o fim, o NPC e devorado
			long ateQuaseOFim = majin.Ficha.majin_digestao_ate - NowMs() - 1000;
			AdiantoDoRelogioDeTeste += ateQuaseOFim;
			andou += ateQuaseOFim;
			ServerPlayer naHora = Caido(majin, "o NPC da hora certa", 10_000, pessoa: false);
			falas = Apertar(majin);
			bool esperou = naHora.Ficha.KO && !naHora.Ficha.dead && Disse(falas, "mais 1 min");
			AdiantoDoRelogioDeTeste += 1001;
			andou += 1001;
			majin.AlvoId = naHora.Id;
			List<string> passadoOFim = Apertar(majin);
			AfirmarMj("16h. (o pedido 343) **A DIGESTAO ACABA NA HORA**: um segundo antes do fim o NPC de 10 mil ainda espera (\"mais 1 min\"); "
					  + "passado o fim, ele e devorado",
					  esperou && Devorado(naHora),
					  $"esperou {esperou}; devorado {Devorado(naHora)}; {Ultimos(falas)} || {Ultimos(passadoOFim)}");

			// ---- 16i. o NPC bem mais fraco arma o PISO: 10 mil contra 1 milhao e 0,01x -- 36 s pela reta, 2 min pelo piso
			ServerPlayer majin2 = ForjarMj("bancada: o Majin do piso (digestao)", PracaDoMajin(), BpDoMajin, majin: true);
			ServerPlayer miudo = Caido(majin2, "o NPC miudo", 10_000, pessoa: false);
			long antesDoMiudo = NowMs();
			falas = Apertar(majin2);
			long piso = majin2.Ficha.majin_digestao_ate;
			AfirmarMj("16i. (o pedido 343) **O NPC FRACO ARMA O PISO DE 2 MINUTOS**: 10 mil contra 1 milhao (0,01x) seria 36 s pela reta -- o "
					  + "piso segura em 2 min",
					  Devorado(miudo) && Math.Abs(piso - (antesDoMiudo + AbsorcaoMajin.DigestaoMinimaMs)) <= 2000,
					  $"devorado {Devorado(miudo)}; digestao em {(piso - antesDoMiudo) / 1000} s; {Ultimos(falas)}");

			// ---- 16j. a digestao VAI PRO DISCO: o que o `Persistir` grava (a ficha sem os buffs, como na familia 15) volta com ela
			var loja = new AccountStore(pasta);
			CharacterSave salvo = AccountStore.DeJogador(majin2, NowMs());
			salvo.Ficha = FichaSemOsBuffs(majin2);
			var conta = new AccountSave { Conta = majin2.Conta };
			conta.Slots[0] = salvo;
			loja.Gravar(conta);
			long doDisco = loja.Carregar(majin2.Conta)?.Slots[0]?.Ficha.majin_digestao_ate ?? 0;
			AfirmarMj("16j. (o pedido 343) **A DIGESTAO VAI PRO DISCO**: a ficha gravada e lida de novo traz a mesma hora -- sair e voltar nao "
					  + "a apaga",
					  doDisco == piso && doDisco > NowMs(), $"na ficha {piso}; do disco {doDisco}; agora {NowMs()}");

			// ---- 16k. a DICA do botao diz o teto e a digestao -- a do Majin e a do selo do bio de sangue Majin -- e o ingles tambem
			var ingles = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
			string dMajin = Dica("Majin", "hab:absorver", AbsorcaoMajin.Verbo);
			string dSangue = Dica(Jandirus.Core.Races.BioAndroids.Raca, "hab:absorver_majin", AbsorcaoMajin.Verbo);
			string enMajin = ingles.Traduzir(dMajin), enSangue = ingles.Traduzir(dSangue);
			AfirmarMj("16k. (o pedido 343) **A DICA DO BOTAO DIZ O TETO E A DIGESTAO**: a do Majin (3x, 1 hora e o piso de 2 minutos) e a do selo "
					  + "do bio de sangue Majin (3x, ate 1 hora) -- e as duas em ingles",
					  dMajin.Contains("3x") && dMajin.Contains("1 hora") && dMajin.Contains("2 minutos") && dSangue.Contains("3x")
					  && dSangue.Contains("1 hora") && enMajin.Contains("1 hour") && enSangue.Contains("1 hour"),
					  $"Majin: {Comeco(dMajin)}... ({dMajin.Length}); sangue: {Comeco(dSangue)}... ({dSangue.Length}); ingles: "
					  + $"{enMajin.Contains("1 hour")}/{enSangue.Contains("1 hour")}");

			// ---- 16l. as frases novas tem ingles
			string enEscapada = ingles.Traduzir(string.Format(AbsorcaoMajin.FraseDaEscapada, "Fulano"));
			string enVitima = ingles.Traduzir(string.Format(AbsorcaoMajin.FraseDaEscapadaPraVitima, "Fulano"));
			string enDigestao = ingles.Traduzir(string.Format(AbsorcaoMajin.FraseDaDigestao, 5));
			AfirmarMj("16l. (o pedido 343) **AS FRASES DO TETO E DA DIGESTAO TEM INGLES**: a escapada (pro Majin e pra vitima) e a digestao",
					  enEscapada.Contains("too strong") && enEscapada.Contains("Fulano") && enVitima.Contains("you escape on your own")
					  && enDigestao.Contains("still digesting") && enDigestao.Contains("5 more min"),
					  $"{enEscapada} | {enVitima} | {enDigestao}");

			// ---- 16m. o MEIO-MAJIN que sabe o Buu Absorb le a dica do selo (o servidor o sela); o bio e quem nao sabe, a da execucao
			string dMeio = Dica("Human", "hab:absorver", AbsorcaoMajin.Verbo);
			string dBio = Dica(Jandirus.Core.Races.BioAndroids.Raca, "hab:absorver", AbsorcaoMajin.Verbo);
			string dSem = Dica("Human", "hab:absorver");
			AfirmarMj("16m. (o pedido 343) **O MEIO-MAJIN LE A DICA DO SELO**: o humano de sangue Majin que sabe o Buu Absorb e selado pelo "
					  + "servidor (`SelaPeloAbsorver`) -- e le a dica do Majin, com o teto de 3x, e nao a da execucao do bio",
					  dMeio == dMajin && dMeio.Contains("3x"), $"igual a do Majin {dMeio == dMajin}; comeca: {Comeco(dMeio)}");
			AfirmarMj("16m. CONTRA-EXEMPLO: o bio (mesmo sabendo o Buu Absorb) e o humano sem a tecnica leem a dica da EXECUCAO",
					  dBio.StartsWith("Uma EXECU", StringComparison.Ordinal) && dSem.StartsWith("Uma EXECU", StringComparison.Ordinal),
					  $"bio: {Comeco(dBio)}; sem: {Comeco(dSem)}");
		}
		finally
		{
			AdiantoDoRelogioDeTeste -= andou;
			Jandirus.Client.PosseDoCliente.DeTeste = posseAntes;
			Jandirus.Client.Verbos.Limpar();
			foreach (Jandirus.Client.Verbo v in verbosAntes) Jandirus.Client.Verbos.Registrar(v);
			try { if (Directory.Exists(pasta)) Directory.Delete(pasta, recursive: true); }
			catch (IOException) { }
		}
	}
}
