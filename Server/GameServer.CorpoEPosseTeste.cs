using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Npc;
using Jandirus.Core.Races;
using Jandirus.Core.Social;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// ============================ O CORPO QUE SE LARGA, SE TROCA E SE GRAVA (`--corpoeposseteste`, 2026-12-24, o pedido 483) ============================
/// Oito defeitos antigos de uma familia so: o que e de UM corpo, ou so da sessao, seguia no outro corpo ou ia pro save.
///   E) o Ki Shield aceso ia pro save;                       F) a fusao que acaba, ou troca de mao, com quem controla fora do proprio corpo;
///   N) a fusao Namekuseijin dentro de uma posse;            M) a mente de quem esta no corpo de outro;
///   K) quem sai do jogo caido no hospedeiro permanente;     I) a invisibilidade na troca de corpo;     C) o karma de quem mata um corpo emprestado;
///   B) o resto do que e de um corpo so: os niveis das tecnicas, a forma, as copias, a gosma, o aperto, quem foi engolido e a gravidade;
///   V) o hospede que so assiste;     S) quem sai de um corpo preso;     H) os ganchos de todo corpo;     D) o servidor que cai no meio do transe.
///
/// Tres jogadores de rede de verdade: o login, a saida e o disco sao os do jogo. Os outros corpos sao forjados.
///     Godot --headless --path . --server --port 9703 --corpoeposseteste
/// </summary>
public sealed partial class GameServer
{
	private int _ok483, _falhas483;
	private bool _rodou483;
	private static readonly string[] Contas483 = ["bancada_cp_a", "bancada_cp_b", "bancada_cp_c"];

	private void Afirmar483(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _ok483++; GD.Print($"[corpoposse]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _falhas483++; GD.PrintErr($"[corpoposse]   FALHA {nome}   [{detalhe}]"); }
	}

	private void ApagarContas483()
	{
		if (_store == null) return;
		foreach (string conta in Contas483)
			System.IO.File.Delete(System.IO.Path.Combine(_store.Pasta, AccountStore.NomeDeArquivo(conta) + ".json"));
	}

	/// <summary>Sai do jogo e volta, pela rede. `noDisco` mexe no personagem gravado entre uma coisa e outra (o save de antes do conserto).</summary>
	private ServerPlayer Relogar483(MesaDeClientesCrus mesa, ClienteCruDeTeste cli, string conta, Action<CharacterSave>? noDisco = null)
	{
		if (!mesa.SaiDoJogo(cli, conta)) throw new InvalidOperationException($"{conta} nao saiu do jogo");
		if (noDisco != null)
		{
			AccountSave salva = _store!.Carregar(conta)!;
			noDisco(salva.Slots[0]!);
			_store.Gravar(salva);
		}
		return mesa.EntraNoMundo(cli, conta, "") ?? throw new InvalidOperationException($"{conta} nao voltou: {cli.Recusa}");
	}

	public void RodarBancadaDoCorpoEPosse(int porta)
	{
		if (_rodou483) return;
		_rodou483 = true;
		_ok483 = _falhas483 = 0;
		GD.Print($"[corpoposse] ================ O CORPO QUE SE LARGA, SE TROCA E SE GRAVA (o pedido 483, porta {porta}) ================");
		ApagarContas483();
		ClienteCruDeTeste[] c = [new(), new(), new()];
		var mesa = new MesaDeClientesCrus(this, porta, c);
		var corpos = new List<ServerPlayer>();
		ServerPlayer Forja(string nome, string raca) { ServerPlayer p = ForjarDonoIc(nome, raca, 30, morto: false); corpos.Add(p); return p; }
		ServerPlayer? Nasce(int i, string nome, string raca)
		{
			if (!mesa.Entra(c[i]) || !mesa.Loga(c[i], Contas483[i])) return null;
			c[i].CriarPersonagem(0, new CharacterDraft
			{
				Name = nome, Race = raca, Planet = SorteioDeRaca.PlanetaDaRaca(raca), Gender = "Male", Age = 30, Porte = "Medium",
				ChosenClass = CharacterDraft.EscolhasDeClasse(raca).FirstOrDefault() ?? "",
				Backstory = "Personagem da bancada do corpo e da posse, de um cliente cru.",
			});
			return mesa.Bombeia(() => c[i].NoMundo || c[i].Recusa != null, 8000) && c[i].NoMundo ? mesa.CorpoDe(Contas483[i]) : null;
		}
		try
		{
			ServerPlayer? eu = Nasce(0, "Tufflecp", "Saiyan"), outro = Nasce(1, "Hospedecp", "Namekian"), visita = Nasce(2, "Visitacp", "Human");
			Afirmar483("(0) PRECONDICAO: os tres jogadores entraram pela porta", eu != null && outro != null && visita != null,
				$"{c[0].Recusa} {c[1].Recusa} {c[2].Recusa}");
			if (eu == null || outro == null || visita == null) return;
			// A FORCA DE NASCENCA E SORTEADA (de 2 a 360 em 29 rodadas) e o poder ESCONDIDO trava em 5: quem nasce com menos que isso nao prova que voltou a vista
			foreach (ServerPlayer p in new[] { eu, outro, visita }) { p.Ficha.BP = 1000; p.Ficha.PowerLevel(); }
			Afirmar483("(0) PRECONDICAO: o poder dos tres passa muito do que o sigilo mostra", eu.Ficha.expressedBP > 50 && outro.Ficha.expressedBP > 50
				&& visita.Ficha.expressedBP > 50, $"{eu.Ficha.expressedBP:0} {outro.Ficha.expressedBP:0} {visita.Ficha.expressedBP:0}");
			eu = Escudo483(mesa, c[0], eu);
			outro = Fusao483(mesa, c[1], eu, outro, visita, Forja);
			eu.Ficha.NeoTuffle = true;
			Mente483(eu, outro, visita);
			Invisivel483(eu, outro, Forja);
			Karma483(eu, outro, Forja);
			eu = Nocaute483(mesa, c[0], eu, Forja);
			eu = Troca483(mesa, c[0], eu, outro, visita, Forja);
			(eu, outro) = Escondido483(mesa, c, eu, outro, visita, Forja);
			Namek483(mesa, eu, outro, visita, Forja);
			Traducao483();
		}
		catch (Exception e) { Afirmar483("(0) a bancada foi ate o fim", false, e.ToString()); }
		finally
		{
			corpos.Reverse();
			foreach (ServerPlayer p in corpos) try { TirarCorpoIc(p); } catch (Exception e) { GD.PrintErr($"[corpoposse] a limpeza de {p.Name}: {e.Message}"); }
			for (int i = 0; i < c.Length; i++) mesa.SaiDoJogo(c[i], Contas483[i]);
			mesa.Fecha();
			ApagarContas483();
			GD.Print($"[corpoposse] ================ {_ok483} OK, {_falhas483} FALHA(S) ================");
		}
	}

	/// <summary>Os dois de pe, cada um no proprio corpo, lado a lado, sem fusao, sem transe e sem espera nenhuma.</summary>
	private void Descansar483(ServerPlayer eu, ServerPlayer outro)
	{
		foreach (ServerPlayer p in new[] { eu, outro })
		{
			if (PosseDoTuffleDe(p.Id) is { } posse && posse.Tuffle == p) SairDoCorpo(p);
			if (p.BonecoLargado != null) VoltarDeOndeEstiver(p, "");
			if (FusaoDe(p.Id) is { } f) Separar(f, "bancada");
			p.Combate.Corpo.Restaurar();
			p.Combate.NocauteRestante = 0;
			(p.Ficha.KO, p.Ficha.dead, p.Ficha.med, p.Ficha.fusion_cooldown_until, p.Ficha.mergulho_bloqueado_ate) = (false, false, false, 0, 0);
			p.Combate.SincronizarVida();
			p.Ficha.Statify();
			p.Ficha.Ki = p.Ficha.MaxKi;
			p.Ficha.PowerLevel();
		}
		Vec2 aoLado = eu.Pos + new Vec2(ZoneCollision.TileSize, 0);
		if (outro.Zone.Equals(eu.Zone)) CravarPosicao(outro, aoLado); else MoveToZone(outro.Id, eu.Zone, aoLado);
	}

	// ============================================================ E) o Ki Shield
	private ServerPlayer Escudo483(MesaDeClientesCrus mesa, ClienteCruDeTeste cli, ServerPlayer eu)
	{
		GD.Print("[corpoposse] -- E) o Ki Shield e o save --");
		string conta = Contas483[0];
		static bool EmDescanso(Fighter? f) => f != null && Math.Abs(f.Tphysdef - 1) < 1e-9 && Math.Abs(f.Tkidef - 1) < 1e-9;
		static string Defesa(Fighter? f) => f == null ? "(sem ficha)" : $"T {f.Tphysdef:0.###}/{f.Tkidef:0.###}, defesa {f.Rphysdef:0.###}/{f.Rkidef:0.###}";
		bool Acende() { eu.Ficha.Ki = eu.Ficha.MaxKi; KiShield(eu); return _escudoAtivo.ContainsKey(eu.Id) && eu.Ficha.Tphysdef > 1.1 && eu.Ficha.Tkidef > 1.1; }

		double defesa = eu.Ficha.Rphysdef;
		Afirmar483("(E1) PRECONDICAO: quem nasce agora tem a defesa em descanso, e a cura dos saves de antes ja marcada", EmDescanso(eu.Ficha)
			&& eu.Ficha.DefesaDoEscudoTirada, Defesa(eu.Ficha));
		for (int volta = 1; volta <= 3; volta++)
		{
			bool aceso = Acende();
			eu = Relogar483(mesa, cli, conta);
			Afirmar483($"(E2) QUEM SAI DO JOGO COM O ESCUDO ACESO volta com a defesa dele, na {volta}a vez", aceso && EmDescanso(eu.Ficha)
				&& !_escudoAtivo.ContainsKey(eu.Id) && Math.Abs(eu.Ficha.Rphysdef / defesa - 1) < 0.01, $"{Defesa(eu.Ficha)}; era {defesa:0.###}");
		}

		bool aceso1, deNovo = Acende();
		string acesa = Defesa(eu.Ficha);
		Persistir(eu);
		Fighter? gravada = mesa.NoDisco(conta)?.Ficha;
		Afirmar483("(E3) O SALVAMENTO COM O ESCUDO DE PE grava a defesa sem ele, e o escudo segue aceso", deNovo && EmDescanso(gravada)
			&& _escudoAtivo.ContainsKey(eu.Id) && Defesa(eu.Ficha) == acesa, $"no disco {Defesa(gravada)} | em jogo {Defesa(eu.Ficha)}");
		LigarBuff(eu, "cp", "cp", new() { ["Tphysdef"] = 3 }, 2);
		Persistir(eu);
		gravada = mesa.NoDisco(conta)?.Ficha;
		Afirmar483("(E3b) ...com um buff aceso junto, saem os dois", EmDescanso(gravada), Defesa(gravada));
		DerrubarBuffs(eu);
		KiShield(eu);
		Afirmar483("(E3c) ...e apagar o escudo devolve a defesa exata", EmDescanso(eu.Ficha) && !_escudoAtivo.ContainsKey(eu.Id), Defesa(eu.Ficha));

		// O CAMPEAO DO MUNDO ANTERIOR sai do jogador de agora, com o que ele tiver aceso
		(double bp, bool bancadas) = (eu.Ficha.BP, CampeaoComAsBancadasDeTeste);
		eu.Ficha.BP = 9e30;
		CampeaoComAsBancadasDeTeste = true;
		aceso1 = Acende();
		LigarBuff(eu, "cp", "cp", new() { ["Tkidef"] = 3 }, 2);
		CharacterSave? campeao = OMaisForteDoMundo()?.Save;
		(bool semNada, string levou) = (campeao?.Nome == eu.Name && EmDescanso(campeao.Ficha), $"{campeao?.Nome} {Defesa(campeao?.Ficha)}");
		CampeaoComAsBancadasDeTeste = bancadas;
		eu.Ficha.BP = bp;
		DerrubarBuffs(eu);
		KiShield(eu);
		Afirmar483("(E6) O CAMPEAO DO WIPE nao leva o escudo nem os buffs de quem o deixou", aceso1 && semNada && EmDescanso(eu.Ficha), levou);

		eu = Relogar483(mesa, cli, conta, s => (s.Ficha.Tphysdef, s.Ficha.Tkidef, s.Ficha.DefesaDoEscudoTirada) = (6.25, 5.5, false));
		Afirmar483("(E4) O SAVE QUE JA LEVOU O ESCUDO volta com a defesa certa", EmDescanso(eu.Ficha) && eu.Ficha.DefesaDoEscudoTirada
			&& Math.Abs(eu.Ficha.Rphysdef / defesa - 1) < 0.01, Defesa(eu.Ficha));
		eu.Ficha.Tphysdef = 2.5;   // o `/set` do admin
		eu = Relogar483(mesa, cli, conta);
		Afirmar483("(E5) ...uma vez so: a defesa que um admin escreve depois fica", Math.Abs(eu.Ficha.Tphysdef - 2.5) < 1e-9, Defesa(eu.Ficha));
		eu.Ficha.Tphysdef = 1;
		return eu;
	}

	// ============================================================ F) a fusao
	private ServerPlayer Fusao483(MesaDeClientesCrus mesa, ClienteCruDeTeste cliDoOutro, ServerPlayer eu, ServerPlayer outro, ServerPlayer visita,
		Func<string, string, ServerPlayer> forja)
	{
		GD.Print("[corpoposse] -- F) a fusao que acaba, ou troca de mao, com quem controla fora do proprio corpo --");
		const string Braco = "Braco esquerdo";
		(outro.Ficha.physoff, outro.Ficha.speed) = (90, 90);   // o stat que a fusao empresta
		bool SemOBraco(ServerPlayer p) => p.Combate.Corpo.Achar(Braco) is { Decepado: true };
		void Preparar()
		{
			Descansar483(eu, outro);
			BodyPart braco = eu.Combate.Corpo.Achar(Braco)!;
			(braco.Decepado, braco.Vida) = (true, 0);
			eu.Combate.SincronizarVida();
		}
		void Funde() => Fundir(eu, outro, TipoDeFusao.Danca, estragada: false);
		void Transe(ServerPlayer p) { p.Ficha.med = true; EntrarNaMente(p); }
		void Leme() => LargarOCorpo(eu, ZonaDoEspaco, new Vec2(500, 500));
		void SemCorpo() { Transe(eu); ServerPlayer b = eu.BonecoLargado!; ZoneList(b.Zone.Hash).Remove(b); }
		Vec2 Anda()   // longe dali: o lugar em que se fundiram nao pode servir de resposta
		{
			CravarPosicao(eu, MapaDaZonaOuCatalogo(eu.Zone)?.PontoLivrePerto(eu.Pos + new Vec2(14 * ZoneCollision.TileSize, 0)) ?? eu.Pos);
			return eu.Pos;
		}
		static string Onde(ServerPlayer p) => $"{p.Zone.Name} {p.Pos.X:0},{p.Pos.Y:0}";

		foreach ((string onde, Action sai) in new (string, Action)[] { ("EM TRANSE", () => Transe(eu)), ("NO LEME", Leme), ("EM TRANSE, com o corpo sumido", SemCorpo) })
			foreach ((string fim, Action<FusaoAtiva> acaba) in new (string, Action<FusaoAtiva>)[]
			{
				("a energia acaba", f => Separar(f, "a energia da fusao acabou")), ("o outro sai do jogo", _ => SoltarDaFusao(outro.Id)),
			})
			{
				Preparar();
				(ZoneKey casa, Vec2 lugar) = (eu.Zone, eu.Pos);
				double cru = eu.Ficha.FuseBuff, forca = eu.Ficha.physoff;
				Funde();
				Vec2 casal = lugar;
				lugar = Anda();
				eu.Ficha.PowerLevel();   // o tique dos atributos: o corpo que fica no chao nasce com o poder da fusao
				bool inteiro = FusaoDe(eu.Id) != null && !SemOBraco(eu) && eu.Ficha.physoff != forca && Vec2.Distance(lugar, casal) > 8 * ZoneCollision.TileSize;
				sai();
				ServerPlayer? noChao = eu.BonecoLargado;
				bool fora = !eu.Zone.Equals(casa) && noChao != null;
				if (onde.EndsWith("sumido", StringComparison.Ordinal)) lugar = casal;   // sem corpo no mundo, a resposta certa e onde os dois se fundiram
				else if (noChao != null) lugar = noChao.Pos;
				double comEla = noChao?.Ficha.expressedBP ?? 0;
				acaba(FusaoDe(eu.Id)!);
				Afirmar483($"(F1) {fim} com quem controla {onde}: o outro nasce ao lado do CORPO dele (sem corpo, onde se fundiram)", inteiro && fora
					&& FusaoDe(outro.Id) == null
					&& outro.Zone.Equals(casa) && Vec2.Distance(outro.Pos, lugar) < 4 * ZoneCollision.TileSize && !NaMente(outro),
					$"o corpo em {casa.Name} {lugar.X:0},{lugar.Y:0}; o outro em {Onde(outro)}; {inteiro} {fora}");
				Afirmar483($"(F2) ...o corpo que ficou no chao perde a fusao junto ({onde})", noChao != null && noChao.Ficha.FuseBuff == cru
					&& noChao.Ficha.physoff == forca && (!TemCorpoProprio(noChao, eu) || SemOBraco(noChao) || onde.EndsWith("sumido", StringComparison.Ordinal))
					&& (!TemCorpoProprio(noChao, eu) || noChao.Ficha.expressedBP < comEla * 0.95),
					$"{noChao?.Ficha.FuseBuff:0.#} era {cru:0.#}; {noChao?.Ficha.physoff:0.##} era {forca:0.##}; poder {comEla:0} -> {noChao?.Ficha.expressedBP:0}");
				VoltarDeOndeEstiver(eu, "");
				Afirmar483($"(F3) ...e ao voltar, o braco que faltava antes de fundir continua faltando ({onde}, {fim})", eu.BonecoLargado == null && SemOBraco(eu)
					&& eu.Ficha.FuseBuff == cru && eu.Ficha.physoff == forca, $"{eu.Combate.Corpo.Achar(Braco)?.Decepado} {eu.Combate.Corpo.Achar(Braco)?.Vida:0.#}");
				CravarPosicao(eu, casal);
			}

		// DOIS EM TRANSE TAMBEM SE FUNDEM: o plano B da volta e o corpo do passageiro, e nao a mente em que ele estava
		Preparar();
		ZoneKey noMundo = eu.Zone;
		Transe(eu);
		Transe(outro);
		bool juntos = NaMente(eu) && outro.Zone.Equals(eu.Zone);
		Funde();
		FusaoAtiva? la = FusaoDe(eu.Id);
		if (eu.BonecoLargado is { } meu) ZoneList(meu.Zone.Hash).Remove(meu);
		if (la != null) Separar(la, "bancada");
		Afirmar483("(F4) OS DOIS QUE SE FUNDEM DENTRO DA MENTE: sem o corpo de quem controla, o outro volta pro lugar do proprio corpo", juntos && la != null
			&& !NaMente(outro) && outro.Zone.Equals(noMundo), $"{juntos}; {Onde(outro)}");

		// PASSAR O CONTROLE
		foreach ((string onde, Action sai) in new (string, Action)[] { ("EM TRANSE", () => Transe(eu)), ("NO LEME", Leme) })
		{
			Preparar();
			(ZoneKey casa, Vec2 lugar) = (eu.Zone, eu.Pos);
			Funde();
			sai();
			bool fora = !eu.Zone.Equals(casa);
			PassarOControle(eu);
			Afirmar483($"(F5) PASSAR O CONTROLE {onde}: o outro assume no corpo, no mundo, e quem entregou nao fica com o pe na mente nem no espaco", fora
				&& FusaoDe(outro.Id) is { } f && f.Dono == outro && outro.Zone.Equals(casa) && Vec2.Distance(outro.Pos, lugar) < 4 * ZoneCollision.TileSize
				&& eu.BonecoLargado == null && !eu.Zone.Equals(casa) && !NaMente(eu), $"{Onde(outro)}; quem entregou em {Onde(eu)}, boneco {eu.BonecoLargado != null}");
			Afirmar483($"(F5b) ...e o braco que faltava em quem entregou volta a faltar nele ({onde})", SemOBraco(eu) && !SemOBraco(outro));
		}

		Preparar();
		Funde();
		Transe(eu);
		ChamarOponenteDaMente(eu, $"{(byte)MenteOponentes.Tipo.Reflexo}:");
		bool lutando = LutandoNaMente(eu);
		ZoneKey mente = eu.Zone;
		List<string> falas = Ouvir(() => PassarOControle(eu));
		Afirmar483("(F6) NO MEIO DE UMA LUTA NA MENTE nao se passa o controle, e quem tenta le o porque", lutando && LutandoNaMente(eu) && eu.Zone.Equals(mente)
			&& FusaoDe(eu.Id)?.Dono == eu && falas.Contains("a luta na mente so acaba quando um dos dois cai -- nao da pra acordar no meio dela."),
			$"{lutando} {eu.Zone.Name}: {string.Join(" / ", falas)}");
		DesfazerOOponente(eu, "");

		Preparar();
		Funde();
		Transe(outro);
		ChamarOponenteDaMente(outro, $"{(byte)MenteOponentes.Tipo.Reflexo}:");
		lutando = LutandoNaMente(outro);
		falas = Ouvir(() => PassarOControle(eu));
		Afirmar483("(F6b) ...nem no meio da luta do OUTRO na mente dele", lutando && LutandoNaMente(outro) && FusaoDe(eu.Id)?.Dono == eu
			&& falas.Contains("seu outro lado está lutando na mente dele: espere a luta acabar pra passar o controle."), string.Join(" / ", falas));
		outro.Combate.Nocautear(20);   // a luta da mente acaba na queda, e ele acorda no tique dela
		VoltarDeOndeEstiver(outro, "");

		// O PASSAGEIRO TAMBEM MEDITA LA DO BOLSO: acordado DEPOIS de assumir, a volta da mente desfazia o corpo novo da fusao
		Preparar();
		ZoneKey aqui = eu.Zone;
		BodyPart dele = outro.Combate.Corpo.Achar(Braco)!;
		(dele.Decepado, dele.Vida) = (true, 0);
		Funde();
		Transe(outro);
		bool sonhando = NaMente(outro) && outro.BonecoLargado != null;
		PassarOControle(eu);
		Afirmar483("(F7) O PASSAGEIRO QUE MERGULHOU NA PROPRIA MENTE acorda antes de assumir, e assume num corpo inteiro", sonhando
			&& FusaoDe(outro.Id)?.Dono == outro && outro.Zone.Equals(aqui) && outro.BonecoLargado == null && !SemOBraco(outro),
			$"{sonhando}; {Onde(outro)}, boneco {outro.BonecoLargado != null}, sem o braco {SemOBraco(outro)}");
		if (FusaoDe(outro.Id) is { } doOutro) Separar(doOutro, "bancada");
		Afirmar483("(F7b) ...e no fim o braco que faltava nele volta a faltar", SemOBraco(outro) && SemOBraco(eu));

		// AS PRISOES DE UMA PESSOA SO: a volta de la esta marcada em quem foi preso, e nao no lugar
		ServerPlayer majin = forja("Majincp", "Majin");
		foreach ((string onde, Action prende, Func<ServerPlayer, bool> saiu, Action solta) in Prisoes483(eu, majin))
		{
			Preparar();
			Vec2 casal = eu.Pos;
			Funde();
			Anda();
			prende();
			bool preso = PrisaoDeUmSo(eu.Zone) && FusaoDe(eu.Id)?.Dono == eu;
			falas = Ouvir(() => PassarOControle(eu));
			Afirmar483($"(F11) {onde} o controle nao troca de maos, e quem tenta le o porque", preso && FusaoDe(eu.Id)?.Dono == eu
				&& falas.Contains("aqui dentro o controle não troca de mãos."), $"{preso} {eu.Zone.Name}: {string.Join(" / ", falas)}");
			Separar(FusaoDe(eu.Id)!, "a energia da fusao acabou");
			Afirmar483($"(F12) A FUSAO QUE ACABA {onde} devolve o outro ao mundo, por onde quem controlava sairia", preso && PrisaoDeUmSo(eu.Zone)
				&& !PrisaoDeUmSo(outro.Zone) && saiu(outro) && Vec2.Distance(outro.Pos, casal) > 8 * ZoneCollision.TileSize, Onde(outro));
			solta();
			CravarPosicao(eu, casal);
		}

		// OS DOIS PRESOS JUNTOS SE FUNDEM: quem tambem estava preso continua preso
		foreach ((string onde, Action prende, Action solta) in new (string, Action, Action)[]
		{
			("SELADO", () => { Selar(eu, 1e30, 0, 0); Selar(outro, 1e30, 0, 0); }, () => { SoltarDoSelo(eu, "bancada"); SoltarDoSelo(outro, "bancada"); }),
			("DENTRO DO MESMO MAJIN", () => { MoveToZone(majin.Id, eu.Zone, eu.Pos); SelarNoMajin(majin, eu); SelarNoMajin(majin, outro); },
				() => CuspirTodosDoMajin(majin.Id, "")),
			("NA ARENA DO BABIDI", () => { foreach (ServerPlayer p in new[] { eu, outro }) { p.VoltaDaNave422 = p.Pos; MoveToZone(p.Id, Arenas422.Zona(false),
				Arenas422.Centro(false)); } }, () => { foreach (ServerPlayer p in new[] { eu, outro }) { Vec2 v = p.VoltaDaNave422!.Value; p.VoltaDaNave422 = null;
				MoveToZone(p.Id, SpawnZone, v); } }),
		})
		{
			Preparar();
			prende();
			ZoneKey prisao = eu.Zone;
			Funde();
			Separar(FusaoDe(eu.Id)!, "bancada");
			Afirmar483($"(F12b) QUEM TAMBEM ESTAVA {onde} volta pra la", PrisaoDeUmSo(prisao) && outro.Zone.Equals(prisao), $"{prisao.Name}; {Onde(outro)}");
			solta();
		}

		// O MAJIN QUE ENGOLIU O CASAL ESTA NO ESPACO: por onde ele sairia nao da pra respirar
		Preparar();
		(ZoneKey zFora, Vec2 vFora) = (eu.Zone, eu.Pos);
		Funde();
		MoveToZone(majin.Id, ZonaDoEspaco, new Vec2(500, 500));
		SelarNoMajin(majin, eu);
		bool engolido = InteriorDoMajin.EhOInterior(eu.Zone);
		Separar(FusaoDe(eu.Id)!, "a energia da fusao acabou");
		Afirmar483("(F21) COM O MAJIN QUE ENGOLIU O CASAL NO ESPACO, o outro volta pra onde os dois se fundiram", engolido && outro.Zone.Equals(zFora)
			&& Vec2.Distance(outro.Pos, vFora) < 4 * ZoneCollision.TileSize, $"{engolido}; {Onde(outro)}");
		CuspirTodosDoMajin(majin.Id, "");
		MoveToZone(eu.Id, zFora, vFora);

		// ONDE ELE ESTAVA AO FUNDIR TAMBEM PODE TER ACABADO: o plano B passa pela mesma pergunta
		foreach ((string qual, ZoneKey planoB) in new[] { ("DENTRO DE UM MAJIN QUE JA O CUSPIU", InteriorDoMajin.De(majin.Id)),
			("NUMA NAVE QUE JA NAO EXISTE", Jandirus.Core.Tech.NaveGrande.ZonaDoInterior(987_654)) })
		{
			Preparar();
			Funde();
			FusaoDe(eu.Id)!.ZonaDoPassageiro = planoB;
			MoveToZone(eu.Id, ZonaDoEspaco, new Vec2(500, 500));   // e ao lado de quem controla ele nao respira
			Separar(FusaoDe(eu.Id)!, "a energia da fusao acabou");
			Afirmar483($"(F20) SE ELE ESTAVA {qual}, acorda no berco", ChaveDePlaneta.Da(outro.Zone) != null && !Espaco.EhEspaco(outro.Zone), Onde(outro));
			MoveToZone(eu.Id, zFora, vFora);
		}
		TirarCorpoIc(majin);
		ZoneKey templo = ZoneKey.Premade(SubZonas.Templo), mae = ZoneKey.Premade("Earth");
		ChaveDePlaneta daMae = ChaveDePlaneta.Da(mae)!.Value;
		foreach (bool acabou in new[] { false, true })
		{
			Preparar();
			Funde();
			FusaoAtiva deLa = FusaoDe(eu.Id)!;
			(deLa.ZonaDoPassageiro, deLa.PosDoPassageiro) = (templo, PontoDeNascimento(templo));
			MoveToZone(eu.Id, ZonaDoEspaco, new Vec2(500, 500));
			if (acabou) _mortos.Por(new EstadoDaMorte { Chave = daMae.Texto, Nome = mae.Name, Fase = FaseDaMorte.Destruido, Motivo = "bancada do corpo e da posse" });
			try { Separar(deLa, "a energia da fusao acabou"); } finally { _mortos.Tirar(daMae); }
			Afirmar483(acabou ? "(F22) SE ELE ESTAVA NO LOOKOUT DE UMA TERRA QUE ACABOU, acorda no berco" : "(F22b) CONTROLE: com a Terra de pe ele volta pro Lookout",
				outro.Zone.Equals(templo) != acabou && !Espaco.EhEspaco(outro.Zone), Onde(outro));
			MoveToZone(eu.Id, zFora, vFora);
		}

		// O MUNDO DE ONDE O PRESO SAIU EXPLODIU ENQUANTO ELE ESTAVA SELADO: quem sai de dentro dele nao cai num planeta que nao existe
		ZoneKey condenado = ZoneKey.Premade("Vegeta");
		ChaveDePlaneta chave = ChaveDePlaneta.Da(condenado)!.Value;
		void SeladoNoPlanetaQueExplode(Action sai)
		{
			(ZoneKey z, Vec2 v) = (eu.Zone, eu.Pos);
			MoveToZone(eu.Id, condenado, PontoDeNascimento(condenado));
			Selar(eu, 1e30, 0, 0);
			TickDasPosses();
			_mortos.Por(new EstadoDaMorte { Chave = chave.Texto, Nome = condenado.Name, Fase = FaseDaMorte.Destruido, Motivo = "bancada do corpo e da posse" });
			try { sai(); } finally { _mortos.Tirar(chave); }
			SoltarDoSelo(eu, "bancada");
			MoveToZone(eu.Id, z, v);
		}
		Preparar();
		Funde();
		SeladoNoPlanetaQueExplode(() => Separar(FusaoDe(eu.Id)!, "a energia da fusao acabou"));
		Afirmar483("(F18) O PLANETA DE ONDE O PRESO SAIU EXPLODIU: o outro acorda no berco, e nao num mundo que acabou", !outro.Zone.Equals(condenado)
			&& !PrisaoDeUmSo(outro.Zone),
			Onde(outro));
		eu.Ficha.NeoTuffle = true;
		Entra483(eu, outro);
		SeladoNoPlanetaQueExplode(() => SairDoCorpo(eu));
		Afirmar483("(F18b) ...e o hospede do Neo Tuffle tambem", !outro.Zone.Equals(condenado) && !PrisaoDeUmSo(outro.Zone), Onde(outro));
		eu.Ficha.NeoTuffle = false;

		// O VACUO, fora de uma nave
		foreach (bool respira in new[] { false, true })
		{
			Preparar();
			(ZoneKey casa, Vec2 lugar) = (eu.Zone, eu.Pos);
			if (respira) outro.Mochila.Guardar(Jandirus.Core.Items.CatalogoDeItens.Traje, 1);
			Funde();
			MoveToZone(eu.Id, ZonaDoEspaco, new Vec2(500, 500));
			bool sabe = RespiraNoVacuo(outro) == respira;
			if (!respira)
			{
				falas = Ouvir(() => PassarOControle(eu));
				Afirmar483("(F13) NO ESPACO, FORA DE UMA NAVE, o controle nao passa pra quem nao respira la", sabe && FusaoDe(eu.Id)?.Dono == eu
					&& falas.Contains("seu outro lado não respira no espaço: pouse antes de passar o controle."), string.Join(" / ", falas));
			}
			Separar(FusaoDe(eu.Id)!, "a energia da fusao acabou");
			bool ondeFundiu = outro.Zone.Equals(casa) && Vec2.Distance(outro.Pos, lugar) < 4 * ZoneCollision.TileSize;
			Afirmar483(respira ? "(F14b) CONTROLE: quem respira la fica ao lado dele, no espaco"
				: "(F14) ...e a fusao que acaba la devolve quem nao respira pra onde os dois se fundiram", sabe && (respira ? Espaco.EhEspaco(outro.Zone)
				: ondeFundiu), Onde(outro));
			if (respira) outro.Mochila.Tirar(Jandirus.Core.Items.CatalogoDeItens.Traje, 1);
			MoveToZone(eu.Id, casa, lugar);
		}
		Preparar();
		outro.Mochila.Guardar(Jandirus.Core.Items.CatalogoDeItens.Traje, 1);
		Funde();
		MoveToZone(eu.Id, ZonaDoEspaco, new Vec2(500, 500));
		PassarOControle(eu);
		bool assumiu = FusaoDe(outro.Id)?.Dono == outro && Espaco.EhEspaco(outro.Zone) && !RespiraNoVacuo(eu);
		if (FusaoDe(outro.Id) is { } noVacuo) Separar(noVacuo, "a energia da fusao acabou");
		Afirmar483("(F13b) QUEM ENTREGOU O CONTROLE NO ESPACO e nao respira la volta pra onde os dois se fundiram", assumiu && eu.Zone.Equals(zFora)
			&& Vec2.Distance(eu.Pos, vFora) < 4 * ZoneCollision.TileSize, $"{assumiu}; {Onde(eu)}");
		outro.Mochila.Tirar(Jandirus.Core.Items.CatalogoDeItens.Traje, 1);
		MoveToZone(eu.Id, zFora, vFora);

		// DOIS MORTOS DE PE NO OUTRO MUNDO: a alma nao e um corpo caido
		Preparar();
		ZoneKey outroMundo = ZoneKey.Premade("Afterlife");
		foreach (ServerPlayer p in new[] { eu, outro }) { p.Ficha.dead = true; MoveToZone(p.Id, outroMundo, PontoDeNascimento(outroMundo)); }
		Funde();
		bool alma = eu.Ficha.dead && !EhCadaver(eu);
		falas = Ouvir(() => PassarOControle(eu));
		Afirmar483("(F19) DOIS MORTOS DE PE NO OUTRO MUNDO passam o controle", alma && FusaoDe(outro.Id)?.Dono == outro, $"{alma}: {string.Join(" / ", falas)}");
		if (FusaoDe(outro.Id) is { } dasAlmas) Separar(dasAlmas, "bancada");
		foreach (ServerPlayer p in new[] { eu, outro }) { p.Ficha.dead = false; MoveToZone(p.Id, zFora, vFora); }
		Preparar();
		Funde();
		outro.Ficha.dead = true;
		falas = Ouvir(() => PassarOControle(eu));
		Afirmar483("(F19b) ...mas fora de la o morto nao assume, e quem tenta le o porque", FusaoDe(eu.Id)?.Dono == eu
			&& falas.Contains("seu outro lado está morto: fora do Outro Mundo ele não assume o controle."), string.Join(" / ", falas));
		outro.Ficha.dead = false;

		// A QUEDA SEM ALGOZ (a gravidade, o sangue, o sol): nao passa pelo funil da derrota
		Preparar();
		(ZoneKey zCasa, Vec2 vLugar) = (eu.Zone, eu.Pos);
		Funde();
		eu.Combate.Nocautear(20);
		TickDaFusao();
		Afirmar483("(F15) O CORPO FUNDIDO QUE CAI SEM NINGUEM BATER se separa", eu.Ficha.KO && FusaoDe(eu.Id) == null && eu.Ficha.FuseBuff == 0
			&& outro.Zone.Equals(zCasa), $"KO {eu.Ficha.KO}, fusao {FusaoDe(eu.Id) != null}; {Onde(outro)}");
		Preparar();
		Funde();
		Transe(eu);
		eu.Combate.Nocautear(20);
		TickDaFusao();
		Afirmar483("(F15b) CONTROLE: cair DENTRO da mente nao separa", eu.Ficha.KO && NaMente(eu) && FusaoDe(eu.Id) != null, $"{eu.Ficha.KO} {eu.Zone.Name}");

		// O PASSAGEIRO QUE OUTRA COISA LEVA DO BOLSO (a chave do torneio, uma pena)
		Preparar();
		Funde();
		Vec2 longe = vLugar + new Vec2(20 * ZoneCollision.TileSize, 0);
		MoveToZone(outro.Id, zCasa, longe);
		TickDaFusao();
		Afirmar483("(F16) O PASSAGEIRO QUE FOI LEVADO DO BOLSO separa a fusao, e fica onde foi posto", FusaoDe(eu.Id) == null && eu.Ficha.FuseBuff == 0
			&& outro.Zone.Equals(zCasa) && outro.Pos.Equals(longe), $"fusao {FusaoDe(eu.Id) != null}; {Onde(outro)}");

		// O BRACO PERDIDO SO NO SONHO
		Descansar483(eu, outro);
		Transe(eu);
		Transe(outro);
		BodyPart noSonho = eu.Combate.Corpo.Achar(Braco)!;
		(noSonho.Decepado, noSonho.Vida) = (true, 0);
		Funde();
		bool fundiu = NaMente(eu) && FusaoDe(eu.Id) != null;
		Separar(FusaoDe(eu.Id)!, "bancada");
		VoltarDeOndeEstiver(eu, "");
		Afirmar483("(F17) O BRACO PERDIDO SO DENTRO DA MENTE nao e arrancado de verdade quando a fusao acaba", fundiu && !SemOBraco(eu), $"{fundiu} {SemOBraco(eu)}");

		// CAIR SEPARA A FUSAO, tambem quando quem cai e o corpo que ele largou
		foreach ((string onde, Action sai) in new (string, Action)[] { ("EM TRANSE", () => Transe(eu)), ("NO LEME", Leme) })
		{
			Preparar();
			(ZoneKey casa, Vec2 casal) = (eu.Zone, eu.Pos);
			Funde();
			Vec2 lugar = Anda();
			sai();
			ServerPlayer caido = eu.BonecoLargado!;
			caido.Combate.Nocautear(20);
			AoPerderALuta(caido, visita, morreu: false);
			Afirmar483($"(F8) QUEM CAI LA FORA COM A ATENCAO {onde} separa a fusao na hora, e o outro fica ao lado do corpo", FusaoDe(eu.Id) == null
				&& FusaoDe(outro.Id) == null && outro.Zone.Equals(casa) && Vec2.Distance(outro.Pos, lugar) < 4 * ZoneCollision.TileSize && !outro.Ficha.KO,
				$"fusao {FusaoDe(eu.Id) != null}; {Onde(outro)}");
			VoltarDeOndeEstiver(eu, "");
			Afirmar483($"(F8b) ...e quem controlava acorda caido, sem o poder da fusao ({onde})", eu.Ficha.KO && eu.Ficha.FuseBuff == 0
				&& eu.Zone.Equals(casa) && SemOBraco(eu),
				$"KO {eu.Ficha.KO}, FuseBuff {eu.Ficha.FuseBuff:0.#}, {Onde(eu)}");
			CravarPosicao(eu, casal);
		}
		Preparar();
		Funde();
		Transe(eu);
		eu.BonecoLargado!.Combate.Nocautear(20);   // caido sem ninguem bater (o sangue, a gravidade)
		PassarOControle(eu);
		Afirmar483("(F9) QUEM ACORDA CAIDO nao entrega o controle", eu.Ficha.KO && FusaoDe(outro.Id)?.Dono != outro && !NaMente(eu), $"KO {eu.Ficha.KO}; {Onde(eu)}");

		// O PASSAGEIRO QUE SAI DO JOGO e gravado onde a separacao o poe
		Preparar();
		(ZoneKey aCasa, Vec2 oLugar) = (eu.Zone, eu.Pos);
		Funde();
		Transe(eu);
		bool noBolso = FusaoDe(outro.Id)?.Passageiro == outro;
		outro = Relogar483(mesa, cliDoOutro, Contas483[1]);
		Afirmar483("(F10) O PASSAGEIRO QUE SAI DO JOGO com quem controla em transe volta no mundo, ao lado do corpo dele", noBolso && outro.Zone.Equals(aCasa)
			&& Vec2.Distance(outro.Pos, oLugar) < 4 * ZoneCollision.TileSize && FusaoDe(eu.Id) == null, $"{noBolso}; {Onde(outro)}");
		Descansar483(eu, outro);
		return outro;
	}

	/// <summary>As prisoes de uma pessoa so: como `eu` vai parar nela, por onde sai quem estava dentro dele, e como ele mesmo sai.</summary>
	private (string Onde, Action Prende, Func<ServerPlayer, bool> Saiu, Action Solta)[] Prisoes483(ServerPlayer eu, ServerPlayer majin) =>
	[
		("NO SELO", () => Selar(eu, 1e30, 0, 0), p => p.Zone.Equals(eu.Selo.ZonaDeVolta) && Vec2.Distance(p.Pos, new Vec2(eu.Selo.VoltaX, eu.Selo.VoltaY)) < 64,
			() => SoltarDoSelo(eu, "bancada")),
		("DENTRO DE UM MAJIN", () => { MoveToZone(majin.Id, eu.Zone, eu.Pos); SelarNoMajin(majin, eu); },
			p => p.Zone.Equals(majin.Zone) && Vec2.Distance(p.Pos, majin.Pos) < 6 * ZoneCollision.TileSize, () => CuspirTodosDoMajin(majin.Id, "")),
		("NA ARENA DO BABIDI", () => { eu.VoltaDaNave422 = eu.Pos; MoveToZone(eu.Id, Arenas422.Zona(false), Arenas422.Centro(false)); },
			p => p.Zone.Equals(SpawnZone) && p.Pos.Equals(eu.VoltaDaNave422!.Value),
			() => { Vec2 v = eu.VoltaDaNave422!.Value; eu.VoltaDaNave422 = null; MoveToZone(eu.Id, SpawnZone, v); }),
	];

	/// <summary>O Neo Tuffle entra no corpo do outro jogador, caido ali do lado (a posse comum), pela porta do verbo.</summary>
	private bool Entra483(ServerPlayer eu, ServerPlayer outro)
	{
		Descansar483(eu, outro);
		outro.Combate.Nocautear(600);
		CravarPosicao(eu, outro.Pos);
		Possuir(eu);
		return PosseDoTuffleDe(eu.Id) is { Permanente: false } && eu.Race == outro.Race;
	}

	/// <summary>
	/// O Neo Tuffle entra no corpo caido de um forjado, pela porta do verbo. So um jogador com tela pode ser tomado na posse comum: ele empresta a
	/// da visita enquanto durar (e devolve nela: ver <see cref="SaiDele483"/>).
	/// </summary>
	private bool EntraNele483(ServerPlayer eu, ServerPlayer outro, ServerPlayer visita, ServerPlayer dele)
	{
		Descansar483(eu, outro);
		dele.Peer = visita.Peer;
		MoveToZone(dele.Id, eu.Zone, eu.Pos);
		dele.Combate.Nocautear(600);
		Possuir(eu);
		return PosseDoTuffleDe(eu.Id) is { Permanente: false } p && p.Hospede == dele;
	}

	private void SaiDele483(ServerPlayer eu, ServerPlayer dele)
	{
		if (PosseDoTuffleDe(eu.Id) != null) SairDoCorpo(eu);
		dele.Peer = null;
	}

	// ============================================================ M) a mente
	private void Mente483(ServerPlayer eu, ServerPlayer outro, ServerPlayer visita)
	{
		GD.Print("[corpoposse] -- M) a mente de quem esta no corpo de outro --");
		string reflexo = $"{(byte)MenteOponentes.Tipo.Reflexo}:";
		bool entrou = Entra483(eu, outro);
		eu.Ficha.med = true;
		EntrarNaMente(eu);
		TickDasPosses();
		Afirmar483("(M1) PRECONDICAO: o Neo Tuffle mergulhou, e o hospede escondido foi arrastado junto", entrou && NaMente(eu) && outro.Zone.Equals(eu.Zone),
			$"{entrou} {eu.Zone.Name} {outro.Zone.Name}");
		List<string> falas = Ouvir(() => Verbo(outro, "mente_sair", ""));
		Afirmar483("(M7) O HOSPEDE ESCONDIDO QUE PEDE PRA ACORDAR continua onde esta, e le que so assiste", outro.Zone.Equals(eu.Zone) && NaMente(eu)
			&& falas.Contains("um Neo Tuffle está no seu corpo: você só assiste."), $"{outro.Zone.Name}: {string.Join(" / ", falas)}");
		falas = Ouvir(() => ChamarOponenteDaMente(eu, reflexo));
		Afirmar483("(M2) A LEMBRANCA SE ERGUE: o hospede escondido nao e visita", LutandoNaMente(eu), string.Join(" / ", falas));
		DesfazerOOponente(eu, "");
		falas = Ouvir(() => ChamarChefe(eu, "bancada_cp"));
		Afirmar483("(M3) ...e a dos chefes tambem nao o conta", falas.Count > 0 && !falas.Exists(x => x.Contains(outro.Name, StringComparison.Ordinal)),
			string.Join(" / ", falas));

		// a visita de verdade continua valendo: quem medita encostado no corpo dele entra na mente dele
		ServerPlayer noChao = eu.BonecoLargado!;
		MoveToZone(visita.Id, noChao.Zone, noChao.Pos + new Vec2(8, 0));
		visita.Ficha.med = true;
		List<string> chegada = Ouvir(() => EntrarNaMente(visita));
		Afirmar483("(M4a) PRECONDICAO: a visita entrou na mente dele", visita.Zone.Equals(eu.Zone), $"{visita.Zone.Name}: {string.Join(" / ", chegada)}");
		falas = Ouvir(() => ChamarOponenteDaMente(eu, reflexo));
		Afirmar483("(M4) CONTROLE: com uma visita de verdade nenhuma lembranca se ergue", eu.CloneId == 0
			&& falas.Contains($"{visita.Name} esta na sua mente -- as lembrancas nao se erguem com visita."), string.Join(" / ", falas));
		var escuta = EscutaDaListaDaMente;
		try
		{
			EscutaDaListaDaMente = [];
			List<string> saida = Ouvir(() => SairDaMente(visita, ""));
			Afirmar483("(M5) QUANDO A VISITA VAI EMBORA, a lista de quem enfrentar volta pro dono da mente", !NaMente(visita)
				&& EscutaDaListaDaMente.Exists(x => x.Quem == eu.Id && x.Abrir), $"{EscutaDaListaDaMente.Count} listas");
			Afirmar483("(M6) ...e so o dono da mente le a chegada e a saida dela: o hospede escondido nao",
				chegada.Count(x => x.StartsWith("outra consciencia", StringComparison.Ordinal)) == 1
				&& saida.Count(x => x.EndsWith("se desfaz da sua mente...", StringComparison.Ordinal)) == 1,
				$"{string.Join(" / ", chegada)} || {string.Join(" / ", saida)}");
		}
		finally { EscutaDaListaDaMente = escuta; }

		MoveToZone(visita.Id, noChao.Zone, noChao.Pos + new Vec2(8, 0));
		visita.Ficha.med = true;
		EntrarNaMente(visita);
		bool voltou = NaMente(visita) && visita.Zone.Equals(eu.Zone) && outro.Zone.Equals(eu.Zone);
		ZoneKey fora = noChao.Zone;
		falas = Ouvir(() => MoveToZone(visita.Id, fora, noChao.Pos));
		Afirmar483("(M8) ...nem quando a visita e arrancada do transe por fora", voltou && !NaMente(visita)
			&& falas.Count(x => x.EndsWith("se desfaz da sua mente...", StringComparison.Ordinal)) == 1, $"{voltou}: {string.Join(" / ", falas)}");
		Descansar483(eu, outro);
	}

	// ============================================================ N) a fusao Namekuseijin
	private void Namek483(MesaDeClientesCrus mesa, ServerPlayer eu, ServerPlayer outro, ServerPlayer visita, Func<string, string, ServerPlayer> forja)
	{
		GD.Print("[corpoposse] -- N) a fusao Namekuseijin dentro de uma posse --");
		const string Minha = "este corpo não é seu: dentro dele não há fusão Namekuseijin.";
		const string Dele = "quem está dentro desse corpo não é um Namekuseijin: a fusão não acontece.";
		bool antes = FusaoNamekSemSkillDeTeste;
		FusaoNamekSemSkillDeTeste = true;
		try
		{
			ServerPlayer nativo = forja("Nativocp", "Namekian"), pessoa = forja("Pessoacp", "Namekian");
			nativo.Papel = new PapelDeNpc(new MoldeDeNpc { Id = "bancada", Nome = "nativo" }, 0);
			(pessoa.Conta, pessoa.Slot) = ("bancada_cp_pessoa", 0);
			void DeFrente(ServerPlayer a, ServerPlayer b)
			{
				if (!b.Zone.Equals(a.Zone)) MoveToZone(b.Id, a.Zone, a.Pos);
				a.Facing = Facing.East;
				CravarPosicao(b, a.Pos + new Vec2(ZoneCollision.TileSize, 0));
			}
			void ProCanto(params ServerPlayer[] quem) { foreach (ServerPlayer p in quem) CravarPosicao(p, eu.Pos + new Vec2(0, 40 * ZoneCollision.TileSize)); }
			bool SemCena() => !_emCenaDeFusao.ContainsKey(eu.Id) && !_pedidosDeFusao.ContainsKey(pessoa.Id) && !_pedidosDeFusao.ContainsKey(eu.Id);

			bool entrou = Entra483(eu, outro);
			ProCanto(pessoa);
			DeFrente(eu, nativo);
			List<string> falas = Ouvir(() => ConvidarParaAFusaoNamekuseijin(eu));
			Afirmar483("(N1) O NEO TUFFLE NUM CORPO NAMEKUSEIJIN nao absorve o NPC da frente, e le o porque", entrou && falas.Contains(Minha) && SemCena(),
				string.Join(" / ", falas));
			(double bp, double banco) = (eu.Ficha.BP, eu.Ficha.hiddenpotential = 1000);
			falas = Ouvir(() => AbsorverNamekuseijin(eu, nativo));
			Afirmar483("(N2) ...nem na hora de consumar: o NPC fica no mundo, e o poder do corpo nao muda", _players.ContainsKey(nativo.Id) && eu.Ficha.BP == bp
				&& eu.Ficha.hiddenpotential == banco && falas.Contains(Minha), $"{eu.Ficha.BP:0} {eu.Ficha.hiddenpotential:0}: {string.Join(" / ", falas)}");

			ProCanto(nativo);
			DeFrente(eu, pessoa);
			falas = Ouvir(() => ConvidarParaAFusaoNamekuseijin(eu));
			Afirmar483("(N3) ...nem convida um jogador", falas.Contains(Minha) && SemCena(), string.Join(" / ", falas));
			CravarPosicao(pessoa, eu.Pos - new Vec2(ZoneCollision.TileSize, 0));
			pessoa.Facing = Facing.East;
			falas = Ouvir(() => ConvidarParaAFusaoNamekuseijin(pessoa));
			Afirmar483("(N4) NINGUEM ABSORVE O CORPO EMPRESTADO: quem convida le o porque, sem o nome de quem esta dentro", falas.Contains(Dele) && SemCena()
				&& !falas.Exists(x => x.Contains(eu.Name, StringComparison.Ordinal)), string.Join(" / ", falas));
			Convidar(eu, pessoa, TipoDeFusao.Namek);
			bool pediu = _pedidosDeFusao.ContainsKey(pessoa.Id);
			falas = Ouvir(() => ResponderAoConvite(pessoa, true, confirmouAAbsorcao: true));
			Afirmar483("(N5) O CONVITE DE ANTES DA POSSE nao fecha no aceite, e os dois leem o porque", pediu && falas.Contains(Dele) && falas.Contains(Minha)
				&& !_sendoPuxadoPraFusao.ContainsKey(eu.Id) && !_emCenaDeFusao.ContainsKey(eu.Id), $"{pediu}: {string.Join(" / ", falas)}");
			_pedidosDeFusao.Remove(pessoa.Id);

			// ...e fora de uma posse ela continua valendo
			Descansar483(eu, outro);
			outro.Ficha.hiddenpotential = 1000;
			bp = outro.Ficha.BP;
			AbsorverNamekuseijin(outro, nativo);
			Afirmar483("(N6) CONTROLE: o Namekuseijin no proprio corpo absorve o NPC, e ganha poder", !_players.ContainsKey(nativo.Id) && outro.Ficha.BP > bp,
				$"{bp:0} -> {outro.Ficha.BP:0}");
			// O ABSORVIDO SAI DO DISCO NA HORA: o ganho de quem absorveu tem de estar la antes
			Persistir(outro);
			bp = outro.Ficha.BP;
			AbsorverNamekuseijin(outro, visita);
			double noDisco = mesa.NoDisco(Contas483[1])?.Ficha.BP ?? 0;
			Afirmar483("(N7) QUEM ABSORVE OUTRO JOGADOR tem o ganho gravado na mesma hora em que o outro some", outro.Ficha.BP > bp && visita.PersonagemConsumido
				&& Math.Abs(noDisco / outro.Ficha.BP - 1) < 1e-6, $"{bp:0} -> {outro.Ficha.BP:0}, no disco {noDisco:0}");
		}
		finally { FusaoNamekSemSkillDeTeste = antes; }
	}

	// ============================================================ I) a invisibilidade
	private void Invisivel483(ServerPlayer eu, ServerPlayer outro, Func<string, string, ServerPlayer> forja)
	{
		GD.Print("[corpoposse] -- I) a invisibilidade na troca de corpo --");
		Fighter propria = eu.Ficha;
		ServerPlayer copiado = forja("Copiadocp", "Human"), rival = forja("Rivalcp", "Human");
		bool Sumido(ServerPlayer p) => _invisiveis.Contains(p.Id) || p.Ficha.isconcealed;
		void Tecnica(ServerPlayer p) { p.Ficha.Ki = p.Ficha.MaxKi; Invisibilidade(p); }
		void Sneak(ServerPlayer p) { _sneakAteG11[p.Id] = NowMs() + 600_000; _invisiveis.Add(p.Id); p.Ficha.isconcealed = true; }
		void Embate(ServerPlayer p)
		{
			if (!rival.Zone.Equals(p.Zone)) MoveToZone(rival.Id, p.Zone, p.Pos);
			CravarPosicao(rival, p.Pos + new Vec2(ZoneCollision.TileSize, 0));
			Comecar(p, rival, NowMs());
		}
		void Comum()
		{
			outro.Combate.Nocautear(600);
			CravarPosicao(eu, outro.Pos);
			Possuir(eu);
		}
		void DeVez() { (copiado.Ficha.dead, copiado.Ficha.KO) = (false, false); HospedarDeVez(eu, copiado); }
		string Como(Fighter f) => $"id {_invisiveis.Contains(eu.Id)}, sigilo {f.isconcealed}, poder {f.expressedBP:0}";

		foreach ((string some, Action<ServerPlayer> sumir) in new (string, Action<ServerPlayer>)[]
			{ ("a tecnica", Tecnica), ("o Sneak", Sneak), ("o Zanzo Clash", Embate) })
			foreach ((string qual, Action entrar) in new (string, Action)[] { ("de um jogador caido", Comum), ("tomado de vez", DeVez) })
			{
				Descansar483(eu, outro);
				double poder = eu.Ficha.expressedBP;
				sumir(eu);
				bool sumiu = Sumido(eu) && propria.isconcealed;
				entrar();
				bool dentro = eu.Ficha != propria;
				Afirmar483($"(I1) QUEM ENTRA INVISIVEL ({some}) no corpo {qual} aparece antes, na ficha dele", sumiu && dentro && !Sumido(eu) && !propria.isconcealed
					&& !_sneakAteG11.ContainsKey(eu.Id) && !_emEmbate.ContainsKey(eu.Id) && !_emEmbate.ContainsKey(rival.Id) && !rival.Ficha.isconcealed,
					$"{sumiu} {dentro}; {Como(eu.Ficha)}; a dele {propria.isconcealed}");
				sumir(eu);
				bool laDentro = Sumido(eu) && eu.Ficha.isconcealed;
				SairDoCorpo(eu);
				eu.Ficha.PowerLevel();
				Afirmar483($"(I2) QUEM SAI INVISIVEL ({some}) do corpo {qual} volta a vista de todos, com o poder dele", laDentro && eu.Ficha == propria && !Sumido(eu)
					&& !_sneakAteG11.ContainsKey(eu.Id) && !_emEmbate.ContainsKey(eu.Id) && eu.Ficha.expressedBP > 5 && Math.Abs(eu.Ficha.expressedBP / poder - 1) < 0.02,
					$"{laDentro}; {Como(eu.Ficha)}, era {poder:0}");
			}

		Descansar483(eu, outro);
		Tecnica(outro);
		bool caiuSumido = Sumido(outro);
		Comum();
		eu.Ficha.PowerLevel();
		Afirmar483("(I3) O HOSPEDE QUE CAIU INVISIVEL: nem ele nem o corpo emprestado ficam com o sigilo", caiuSumido && eu.Ficha != propria
			&& !Sumido(eu) && !Sumido(outro)
			&& eu.Ficha.expressedBP > 5, $"{caiuSumido}; {Como(eu.Ficha)}; o hospede {Sumido(outro)}");
		Descansar483(eu, outro);
		TirarCorpoIc(rival);   // a prova da fusao Namekuseijin procura quem esta na frente
	}

	// ============================================================ C) o karma
	private void Karma483(ServerPlayer eu, ServerPlayer outro, Func<string, string, ServerPlayer> forja)
	{
		GD.Print("[corpoposse] -- C) o karma de quem mata um corpo emprestado --");
		ServerPlayer copiado = forja("Vitimacp", "Human");
		Descansar483(eu, outro);
		HospedarDeVez(eu, copiado);
		bool dentro = PosseDoTuffleDe(eu.Id) is { Permanente: true };
		eu.KarmaDaMorteContado = true;   // de uma morte anterior dele, que ja foi contada
		int tinha = outro.Karma;
		eu.Combate.Morrer(ignorarSeguro: true);
		List<string> frases = Ouvir(() => KarmaPorMatarJogador(eu, outro));
		int depois = outro.Karma;
		Afirmar483("(C1) MATAR O CORPO EMPRESTADO DE QUEM JA TINHA MORRIDO UMA VEZ mexe no karma de quem mata", dentro && eu.Ficha.dead && depois != tinha,
			$"{dentro} {eu.Ficha.dead}: {tinha} -> {depois}");
		Afirmar483("(C1b) ...e quem matou le o nome do corpo, e nao o do Neo Tuffle dentro dele", frases.Exists(f => f.Contains(copiado.Name, StringComparison.Ordinal))
			&& !frases.Exists(f => f.Contains(eu.Name, StringComparison.Ordinal)), string.Join(" / ", frases));
		KarmaPorMatarJogador(eu, outro);
		Afirmar483("(C2) ...e a mesma morte nao conta duas vezes", outro.Karma == depois, $"{depois} -> {outro.Karma}");
		if (PosseDoTuffleDe(eu.Id) != null) SairDoCorpo(eu);
		eu.Ficha.dead = false;
		eu.RelogioDaMorte = 0;
		Descansar483(eu, outro);

		copiado = forja("Vilaocp", "Human");
		HospedarDeVez(eu, copiado);
		int meu = eu.Karma;
		(eu.Karma, eu.KarmaDaMorteContado) = (-5000, false);
		eu.Combate.Morrer(ignorarSeguro: true);
		frases = Ouvir(() => KarmaPorMatarJogador(eu, outro));
		Afirmar483("(C1c) ...tambem quando quem estava la dentro e uma alma perversa", frases.Exists(f => f.Contains("alma perversa", StringComparison.Ordinal)
			&& f.Contains(copiado.Name, StringComparison.Ordinal)) && !frases.Exists(f => f.Contains(eu.Name, StringComparison.Ordinal)), string.Join(" / ", frases));
		if (PosseDoTuffleDe(eu.Id) != null) SairDoCorpo(eu);
		(eu.Karma, eu.Ficha.dead, eu.RelogioDaMorte) = (meu, false, 0);
		Descansar483(eu, outro);
	}

	// ============================================================ K) o hospedeiro permanente que volta do disco
	private ServerPlayer Nocaute483(MesaDeClientesCrus mesa, ClienteCruDeTeste cli, ServerPlayer eu, Func<string, string, ServerPlayer> forja)
	{
		GD.Print("[corpoposse] -- K) quem sai do jogo dentro do hospedeiro permanente --");
		string conta = Contas483[0];
		HospedarDeVez(eu, forja("Tomadocp", "Human"));
		Afirmar483("(K1) PRECONDICAO: o Neo Tuffle tomou um corpo de vez", PosseDoTuffleDe(eu.Id) is { Permanente: true });

		eu.Ficha.Ki = eu.Ficha.MaxKi;
		eu.Ficha.DefesaDoEscudoTirada = true;   // quem tira o escudo da copia aqui e o save, e nao a cura do login
		KiShield(eu);
		bool aceso = eu.Ficha.Tphysdef > 1.1;
		eu.Combate.Nocautear(30);
		bool caiu = eu.Ficha.KO;
		eu = Relogar483(mesa, cli, conta);
		bool voltou = PosseDoTuffleDe(eu.Id) is { Permanente: true };
		double falta = eu.Combate.NocauteRestante;
		Afirmar483("(K2) QUEM SAI DO JOGO CAIDO LA DENTRO volta caido, com a contagem andando", caiu && voltou && eu.Ficha.KO
			&& falta > 0 && falta <= SegundosDoNocauteDoLogin,
			$"caiu {caiu}, voltou {voltou}, KO {eu.Ficha.KO}, faltam {falta:0.#} s");
		int tiques = 0;
		while (eu.Ficha.KO && tiques++ < (SegundosDoNocauteDoLogin + 3) / Protocol.TickSeconds) eu.Combate.Tick(Protocol.TickSeconds);
		Afirmar483("(K3) ...e levanta", !eu.Ficha.KO && PosseDoTuffleDe(eu.Id) != null, $"{tiques * Protocol.TickSeconds:0.#} s");
		Afirmar483("(K4) ...com a defesa do corpo, sem o Ki Shield que tinha aceso", aceso && Math.Abs(eu.Ficha.Tphysdef - 1) < 1e-9
			&& Math.Abs(eu.Ficha.Tkidef - 1) < 1e-9,
			$"{eu.Ficha.Tphysdef:0.###} {eu.Ficha.Tkidef:0.###}");

		eu = Relogar483(mesa, cli, conta, s =>
		{
			Fighter f = s.Hospedeiro!.Ficha;
			(f.isconcealed, f.powerMod, f.relaxado, f.gosmaNoMapaMod, f.Tphysdef, f.Tkidef, f.DefesaDoEscudoTirada) = (true, 0.4, true, 0, 4.5, 4.5, false);
		});
		eu.Ficha.PowerLevel();
		Afirmar483("(K5) A COPIA GRAVADA SUMIDA, contida e com a defesa do escudo volta a vista, com o poder e a defesa dela", PosseDoTuffleDe(eu.Id) != null
			&& eu.Ficha is { isconcealed: false, powerMod: 1, relaxado: false, gosmaNoMapaMod: 1, Tphysdef: 1, Tkidef: 1, DefesaDoEscudoTirada: true }
			&& eu.Ficha.expressedBP > 5,
			$"sigilo {eu.Ficha.isconcealed}, powerMod {eu.Ficha.powerMod}, relaxado {eu.Ficha.relaxado}, gosma {eu.Ficha.gosmaNoMapaMod}, "
			+ $"T {eu.Ficha.Tphysdef}/{eu.Ficha.Tkidef}, poder {eu.Ficha.expressedBP:0}");
		SairDoCorpo(eu);
		return eu;
	}

	// ============================================================ B) o que troca com o corpo
	private ServerPlayer Troca483(MesaDeClientesCrus mesa, ClienteCruDeTeste cli, ServerPlayer eu, ServerPlayer outro, ServerPlayer visita,
		Func<string, string, ServerPlayer> forja)
	{
		GD.Print("[corpoposse] -- B) o que e de um corpo e nao pode seguir no outro --");
		string conta = Contas483[0];
		ServerPlayer Tomado(string nome, string raca) { ServerPlayer p = forja(nome, raca); MoveToZone(p.Id, eu.Zone, eu.Pos + new Vec2(64, 0)); return p; }
		static string Poder(Fighter f) => $"forma x{f.ssjBuff:0.##}, Ki x{f.trueKiMod:0.##}, copias {f.splitformCount}, "
			+ $"rabo x{f.raboPresoMod:0.##}, gosma x{f.gosmaNoMapaMod:0.##}";

		// ---- OS NIVEIS DAS TECNICAS
		Descansar483(eu, outro);
		string minha = _skills!.Todas.First(s => Jandirus.Core.Skills.RegrasDeNivel.Get(s.Path) != null && !outro.Livro.Sabe(s.Path) && s.Path != SkillDoKi).Path;
		eu.Livro.Dar(minha);
		eu.Livro.Dar(SkillDoKi);
		eu.Niveis.Por(minha, 1, 7);
		outro.Livro.Dar(SkillDoKi);
		outro.Niveis.Por(SkillDoKi, 21);
		eu.Niveis.Por(SkillDoKi, 5);
		bool entrou = Entra483(eu, outro);
		TicarNiveisDe(eu);
		int laDentro = eu.Niveis.Nivel(SkillDoKi);
		SairDoCorpo(eu);
		TicarNiveisDe(eu);
		Afirmar483("(B1) OS NIVEIS DAS TECNICAS que o corpo tomado nao conhece continuam com o Neo Tuffle na volta", entrou && eu.Niveis.Nivel(minha) == 1
			&& eu.Niveis.Exp(minha) >= 7 && eu.Niveis.Nivel(SkillDoKi) == 5,
			$"{entrou} {minha}: {eu.Niveis.Nivel(minha)} ({eu.Niveis.Exp(minha):0.#}); o Ki {eu.Niveis.Nivel(SkillDoKi)}");
		Afirmar483("(B2) ...e la dentro valem os do hospede", laDentro == 21, $"{laDentro}");

		// ---- A FORMA EM QUE O HOSPEDE CAIU
		foreach ((string qual, bool deVez) in new[] { ("de um jogador caido", false), ("tomado de vez", true) })
		{
			Descansar483(eu, outro);
			ServerPlayer frost = deVez ? Tomado("Frostcp", "Frost Demon") : outro;
			string alta = deVez ? "frost7" : "ssj1";
			frost.Forma.Entrar(alta);
			AplicarForma(frost);
			double forte = frost.Ficha.ssjBuff;
			if (deVez) HospedarDeVez(eu, frost); else { frost.Combate.Nocautear(600); CravarPosicao(eu, frost.Pos); Possuir(eu); }
			string piso = Jandirus.Core.Forms.Catalogo.IdDoPiso(Perfil(eu));
			double esperado = MultiplicadorDaForma(eu);
			Afirmar483($"(B3) O CORPO {qual} QUE CAIU TRANSFORMADO nao da o poder da forma a quem entra", forte > 1.5 && PosseDoTuffleDe(eu.Id) != null
				&& eu.Forma.Atual == piso && Math.Abs(eu.Ficha.ssjBuff - esperado) < 1e-9 && eu.Ficha.ssjBuff < forte / 1.4,
				$"{alta} x{forte:0.##}; piso {piso}: {Poder(eu.Ficha)}");
			var anuncios = EscutaDeAnuncios;
			try
			{
				EscutaDeAnuncios = [];
				eu.Forma.Entrar(alta);
				AplicarForma(eu);
				SairDoCorpo(eu);
				Afirmar483($"(B4) ...e quem sai transformado do corpo {qual} volta na forma dele, tambem na tela dos outros", eu.Forma.NaBase
					&& Math.Abs(eu.Ficha.ssjBuff - 1) < 1e-9
					&& EscutaDeAnuncios.Exists(x => x.Item1 == eu.Id && x.Item2 == alta && x.Item3 == eu.Forma.Atual),
					$"{eu.Forma.Atual}: {Poder(eu.Ficha)}; {EscutaDeAnuncios.Count} anuncios");
			}
			finally { EscutaDeAnuncios = anuncios; }
			frost.Forma.Atual = Jandirus.Core.Forms.Catalogo.IdDoPiso(Perfil(frost));
			AplicarForma(frost);
		}

		// ---- AS COPIAS DO SPLIT FORM, A GOSMA E O APERTO: a ficha e de um, o registro e do id
		Descansar483(eu, outro);
		int Copias(int id) => _splitformsG12.Values.Count(s => s.Master == id);
		void Divide(ServerPlayer p) { p.Ficha.Ki = p.Ficha.MaxKi; DividirOCorpoG12(p); }
		Divide(eu);
		Fighter propria = eu.Ficha;
		bool dividiu = Copias(eu.Id) == 1 && propria.splitformCount == 1;
		HospedarDeVez(eu, Tomado("Divididocp", "Human"));
		Afirmar483("(B5) QUEM ENTRA NUM CORPO COM UMA COPIA DE PE a desfaz antes, e a ficha dele volta inteira", dividiu && Copias(eu.Id) == 0
			&& propria.splitformCount == 0 && eu.Ficha.splitformCount == 0, $"{dividiu}; a dele: {Poder(propria)}");
		Divide(eu);
		bool dividiuLa = Copias(eu.Id) == 1 && eu.Ficha.splitformCount == 1;
		SairDoCorpo(eu);
		Afirmar483("(B5b) ...e a copia feita la dentro nao sai com ele", dividiuLa && Copias(eu.Id) == 0 && eu.Ficha == propria && propria.splitformCount == 0,
			Poder(eu.Ficha));
		Divide(eu);
		dividiu = eu.Ficha.splitformCount == 1;
		eu = Relogar483(mesa, cli, conta);
		Afirmar483("(B6) QUEM SAI DO JOGO DIVIDIDO volta com o poder inteiro", dividiu && eu.Ficha.splitformCount == 0 && Copias(eu.Id) == 0, Poder(eu.Ficha));

		ServerPlayer gordo = Tomado("Gosmacp", "Majin"), rabudo = Tomado("Rabocp", "Saiyan"), mao = Tomado("Maocp", "Human");
		PorAGosma(gordo, cobra: true);
		bool larga = TemGosma(gordo.Id) && gordo.Ficha.gosmaNoMapaMod < 1;
		HospedarDeVez(eu, gordo);
		Afirmar483("(B7) O CORPO DE UM MAJIN COM A GOSMA NO MAPA vem sem o preco dela", larga && PosseDoTuffleDe(eu.Id) != null && eu.Ficha.gosmaNoMapaMod == 1
			&& !TemGosma(gordo.Id),
			$"{larga}; {Poder(eu.Ficha)}");
		SairDoCorpo(eu);
		(mao.Facing, rabudo.Facing) = (Facing.East, Facing.East);
		CravarPosicao(mao, rabudo.Pos - new Vec2(ZoneCollision.TileSize, 0));
		Prender(mao, rabudo);
		bool preso = rabudo.PresoPeloRabo && rabudo.Ficha.raboPresoMod < 1;
		HospedarDeVez(eu, rabudo);
		Afirmar483("(B8) O CORPO PRESO PELO RABO e solto na entrada, e vem com o poder inteiro", preso && PosseDoTuffleDe(eu.Id) != null && eu.Ficha.raboPresoMod == 1
			&& mao.AgarrandoId == 0, $"{preso}; {Poder(eu.Ficha)}; a mao segura {mao.AgarrandoId}");
		CravarPosicao(mao, eu.Pos - new Vec2(ZoneCollision.TileSize, 0));
		eu.Facing = Facing.East;
		Prender(mao, eu);
		preso = eu.PresoPeloRabo;
		SairDoCorpo(eu);
		Afirmar483("(B8b) ...e quem sai de um corpo preso sai solto", preso && mao.AgarrandoId == 0 && eu.AgarradoPorId == 0 && !eu.PresoPeloRabo
			&& eu.Ficha.raboPresoMod == 1,
			$"{preso}; {Poder(eu.Ficha)}");

		HospedarDeVez(eu, Tomado("Bracocp", "Human"));
		MoveToZone(visita.Id, eu.Zone, eu.Pos + new Vec2(ZoneCollision.TileSize, 0));
		eu.Facing = Facing.East;
		Prender(eu, visita);
		preso = PosseDoTuffleDe(eu.Id) != null && eu.AgarrandoId == visita.Id && visita.AgarradoPorId == eu.Id;
		SairDoCorpo(eu);
		Afirmar483("(B8d) ...e quem o corpo tomado segurava fica livre", preso && eu.AgarrandoId == 0 && visita.AgarradoPorId == 0,
			$"{preso}; segura {eu.AgarrandoId}, a visita nas maos de {visita.AgarradoPorId}");

		(eu.Facing, rabudo.Facing) = (Facing.East, Facing.East);
		(rabudo.Ficha.dead, rabudo.Ficha.KO, rabudo.Ficha.maestriaDoRabo) = (false, false, 0);
		CravarPosicao(eu, rabudo.Pos - new Vec2(ZoneCollision.TileSize, 0));
		Prender(eu, rabudo);
		preso = eu.AgarrandoId == rabudo.Id && rabudo.Ficha.raboPresoMod < 1;
		HospedarDeVez(eu, rabudo);
		Afirmar483("(B8c) O CORPO QUE ELE MESMO SEGURAVA PELO RABO vem com o poder inteiro", preso && PosseDoTuffleDe(eu.Id) != null && eu.Ficha.raboPresoMod == 1
			&& eu.AgarrandoId == 0, $"{preso}; {Poder(eu.Ficha)}");
		SairDoCorpo(eu);

		// ---- QUEM ELE ENGOLIU NUM CORPO MAJIN
		HospedarDeVez(eu, Tomado("Bocacp", "Majin"));
		visita.Visual.Roupa.Add(new Jandirus.Core.Appearance.PecaDeRoupa("bancada/colete"));
		SelarNoMajin(eu, visita);
		bool engoliu = InteriorDoMajin.EhOInterior(visita.Zone) && AbsorvidosPor(eu.Id).Count == 1 && eu.LookDoMajin != null;
		SairDoCorpo(eu);
		Afirmar483("(B9) QUEM ELE ENGOLIU NUM CORPO MAJIN sai quando ele sai do corpo", engoliu && !InteriorDoMajin.EhOInterior(visita.Zone)
			&& AbsorvidosPor(eu.Id).Count == 0
			&& eu.VerbosAbsorvidos == null && eu.LookDoMajin == null,
			$"{engoliu}; {visita.Zone.Name}, {AbsorvidosPor(eu.Id).Count} dentro, vestido dele {eu.LookDoMajin != null}");
		visita.Visual.Roupa.RemoveAll(p => p.Caminho == "bancada/colete");
		HospedarDeVez(eu, Tomado("Fomecp", "Majin"));
		ServerPlayer comida = Tomado("Comidacp", "Human");
		comida.Papel = new PapelDeNpc(new MoldeDeNpc { Id = "bancada", Nome = "comida" }, 0);
		DevorarPeloMajin(eu, comida);
		double emprestado = eu.Ficha.majin_absorb_bp;
		eu.Forma.Entrar("ssj1");
		AplicarForma(eu);
		(eu.Ficha.studying, eu.Ficha.kibuffon, eu.Ficha.splitformCount) = (1, 1, 1);   // o que um servidor que cai com ele la dentro deixa na copia
		int meuKi = PosseDoTuffleDe(eu.Id)!.NiveisDoTuffle.Nivel(SkillDoKi), ki = 33;
		eu.Livro.Dar(SkillDoKi);
		eu.Niveis.Por(SkillDoKi, ki);
		double transformado = eu.Ficha.ssjBuff;
		eu = Relogar483(mesa, cli, conta);
		Afirmar483("(B10) QUEM SAI DO JOGO TRANSFORMADO no hospedeiro permanente volta no piso dele, sem o poder da forma", transformado > 1.5
			&& PosseDoTuffleDe(eu.Id) != null
			&& eu.Forma.Atual == Jandirus.Core.Forms.Catalogo.IdDoPiso(Perfil(eu)) && Math.Abs(eu.Ficha.ssjBuff - MultiplicadorDaForma(eu)) < 1e-9
			&& eu.Ficha.ssjBuff < 1.01,
			$"x{transformado:0.##} -> {eu.Forma.Atual}: {Poder(eu.Ficha)}");
		Afirmar483("(B11) ...sem o estudo, o buff de Ki e as copias da sessao", eu.Ficha.studying == 0 && eu.Ficha.kibuffon == 0 && eu.Ficha.splitformCount == 0,
			$"{eu.Ficha.studying} {eu.Ficha.kibuffon} {eu.Ficha.splitformCount}");
		Afirmar483("(B12) ...e com quem a copia devorou ainda dentro dela", emprestado > 0 && AbsorvidosPor(eu.Id).Count == 1
			&& Math.Abs(eu.Ficha.majin_absorb_bp - emprestado) < 1e-6, $"{emprestado:0.#} -> {eu.Ficha.majin_absorb_bp:0.#}, {AbsorvidosPor(eu.Id).Count} dentro");
		CuspirTodosDoMajin(eu.Id, "");
		Afirmar483("(B12b) ...que leva o poder emprestado embora quando sai", eu.Ficha.majin_absorb_bp == 0, $"{eu.Ficha.majin_absorb_bp:0.#}");
		Afirmar483("(B13) ...e os niveis de cada corpo no lugar", eu.Niveis.Nivel(SkillDoKi) == ki
			&& PosseDoTuffleDe(eu.Id)?.NiveisDoTuffle.Nivel(SkillDoKi) == meuKi && meuKi != ki,
			$"na copia {eu.Niveis.Nivel(SkillDoKi)}, dele {PosseDoTuffleDe(eu.Id)?.NiveisDoTuffle.Nivel(SkillDoKi)} (era {meuKi})");

		eu = Relogar483(mesa, cli, conta, s => s.Hospedeiro!.Niveis = null);
		Afirmar483("(B13b) O SAVE DE ANTES, sem os niveis da copia, segue com os que tinha", eu.Niveis.Nivel(SkillDoKi) == meuKi,
			$"{eu.Niveis.Nivel(SkillDoKi)} (era {meuKi})");
		eu.Niveis.Por(SkillDoKi, ki);
		SairDoCorpo(eu);
		Afirmar483("(B13c) ...e quem deixa o hospedeiro permanente volta aos niveis dele", eu.Niveis.Nivel(SkillDoKi) == meuKi,
			$"{eu.Niveis.Nivel(SkillDoKi)} (era {meuKi})");

		// ---- A GRAVIDADE DE ONDE ELE SAI
		foreach ((string qual, bool deVez) in new[] { ("tomado de vez", true), ("de um jogador caido", false) })
		{
			if (PosseDoTuffleDe(eu.Id) != null) SairDoCorpo(eu);
			ZoneKey leve = ZoneKey.Premade("Earth"), pesado = ZoneKey.Premade("Vegeta");
			MoveToZone(eu.Id, leve, PontoDeNascimento(leve));
			if (deVez) HospedarDeVez(eu, Tomado("Pesocp", "Human")); else Entra483(eu, outro);
			bool dentro = PosseDoTuffleDe(eu.Id) != null;
			MoveToZone(eu.Id, pesado, PontoDeNascimento(pesado));
			double la = eu.Ficha.Planetgrav;
			SairDoCorpo(eu);
			Afirmar483($"(B14) QUEM SAI DO CORPO {qual} NOUTRO PLANETA sente a gravidade de la", dentro && la > 1.5 && eu.Zone.Equals(pesado)
				&& Math.Abs(eu.Ficha.Planetgrav - la) < 1e-9, $"{la:0.#} no corpo, {eu.Ficha.Planetgrav:0.#} no dele");
		}
		ZoneKey terra = ZoneKey.Premade("Earth");
		MoveToZone(eu.Id, terra, PontoDeNascimento(terra));
		Descansar483(eu, outro);
		foreach (ServerPlayer p in new[] { gordo, rabudo, mao }) TirarCorpoIc(p);

		// ---- A LOUCURA DO MAJIN (a saga dele) E DAQUELE CORPO: a Forma Pura, as redeas da IA, a outra metade e a vinheta
		var escuta = EscutaDaLoucura;
		foreach ((string qual, bool deVez) in new[] { ("TOMADO DE VEZ", true), ("DE UM JOGADOR CAIDO", false) })
		{
			ServerPlayer louco = Tomado("Loucocp", "Majin"), depois = Tomado("Depoiscp", "Human");   // o tomado de vez morre: um par por volta
			louco.Ficha.Class = louco.Class = Jandirus.Core.Races.SagaDoMajin.Classe;
			try
			{
				if (deVez) { Descansar483(eu, outro); HospedarDeVez(eu, louco); } else EntraNele483(eu, outro, visita, louco);
				EscutaDaLoucura = [];
				(eu.Ficha.majin_saga_form, eu.Ficha.majin_pure_unlocked, eu.Ficha.majin_sanidade) = (2, true, 1e-6);
				SoltarAOutraMetade(eu);
				ServerPlayer? metade = OutraMetadeDe(eu.Id);
				AjustarFormaDoMajin(eu);
				eu.CenaSegundos = 0;   // a cena da forma passou
				TickDaLoucuraDoMajin(eu, 0.1);
				bool insano = metade != null && eu.CerebroDaPosse != null && EscutaDaLoucura.Exists(x => x.Quem == eu.Id && x.Insano);
				string como = $"metade {metade != null}, redeas {eu.CerebroDaPosse != null}, {eu.Forma.Atual}, piso '{eu.PisoDoMajin}'";
				SaiDele483(eu, louco);
				Afirmar483($"(B16) SAIR DO CORPO LOUCO DE UM MAJIN {qual}: a IA larga as redeas, e o Neo Tuffle volta a mandar no proprio corpo", insano
					&& PosseDoTuffleDe(eu.Id) == null && eu.CerebroDaPosse == null && eu.Cerebro == null, como);
				Afirmar483($"(B17) ...a outra metade vai embora, em vez de caca-lo ({qual})", insano && OutraMetadeDe(eu.Id) == null
					&& !_players.ContainsKey(metade!.Id));
				Afirmar483($"(B18) ...e a tela dele perde a vinheta da loucura ({qual})", insano && EscutaDaLoucura.Last(x => x.Quem == eu.Id) is { Sanidade: 255,
					Insano: false },
					string.Join(" / ", EscutaDaLoucura));
				HospedarDeVez(eu, depois);
				Afirmar483($"(B15) ...e o proximo corpo que ele toma nao nasce na Forma Pura ({qual})", insano && PosseDoTuffleDe(eu.Id) != null
					&& eu.Race == "Human" && eu.Forma.Atual == Jandirus.Core.Forms.Catalogo.IdBase && eu.Ficha.ssjBuff < 1.01,
					$"{eu.Race} {eu.Forma.Atual}: {Poder(eu.Ficha)}");
				SairDoCorpo(eu);
			}
			finally { EscutaDaLoucura = escuta; louco.Peer = null; }
		}

		// ---- A EVOLUCAO DENTRO DO CORPO TOMADO
		int meuCorpo = eu.Visual.Corpo;
		ServerPlayer bio = Tomado("Evolucp", Jandirus.Core.Races.BioAndroids.Raca), daSaga = Tomado("Sagacp", "Majin");
		(bio.Ficha.bio_lab_born, bio.Ficha.bio_stage) = (true, Jandirus.Core.Races.BioAndroids.Imperfeito);
		daSaga.Ficha.Class = daSaga.Class = Jandirus.Core.Races.SagaDoMajin.Classe;
		static int DoBio(int degrau) => Jandirus.Core.Races.BioAndroids.IndiceDoCorpo(degrau);
		foreach ((string qual, ServerPlayer corpo, Action evolui, int certo) in new (string, ServerPlayer, Action, int)[]
		{
			("VIRA LARVA", bio, () => VirarLarva(eu), DoBio(Jandirus.Core.Races.BioAndroids.Larva)),
			("ROMPE A LARVA", bio, () => AmadurecerALarva(eu), DoBio(Jandirus.Core.Races.BioAndroids.Imperfeito)),
			("SOBE DE DEGRAU", bio, () => SubirDegrauDoBio(eu, Jandirus.Core.Races.BioAndroids.SemiPerfeito), DoBio(Jandirus.Core.Races.BioAndroids.SemiPerfeito)),
			("SOBE NA SAGA DO MAJIN", daSaga, () => AvancarASaga(eu, 1), Jandirus.Core.Races.SagaDoMajin.CorpoDaForma(1)),
		})
		{
			if (eu.CorpoDaPosse?.Nome != corpo.Name) { Descansar483(eu, outro); HospedarDeVez(eu, corpo); }
			(eu.Visual.Corpo, eu.CorpoDaPosse!.Visual.Corpo) = (5, 6);   // duas caras que nenhum degrau da: a da larva e a 0, igual a de qualquer um
			evolui();
			eu.CenaSegundos = 0;
			Afirmar483($"(B19) O CORPO TOMADO QUE {qual} muda a cara dele, e nao a do Neo Tuffle", eu.CorpoDaPosse?.Visual.Corpo == certo && eu.Visual.Corpo == 5,
				$"o corpo {eu.CorpoDaPosse?.Visual.Corpo} (certo {certo}), o Tuffle {eu.Visual.Corpo} (era 5)");
		}
		eu.Visual.Corpo = meuCorpo;

		// ---- O ESTUDO (`Study Other`) escreve na ficha de quem estudava
		Descansar483(eu, outro);
		MoveToZone(visita.Id, eu.Zone, eu.Pos + new Vec2(ZoneCollision.TileSize, 0));
		EstudarOutroG13(eu, visita.Name);
		bool estudava = eu.Ficha.studying == 1 && _estudoG13.ContainsKey(eu.Id);
		Entra483(eu, outro);
		bool parou = PosseDoTuffleDe(eu.Id) != null && eu.Ficha.studying == 0 && !_estudoG13.ContainsKey(eu.Id);
		EstudarOutroG13(eu, visita.Name);
		bool estudaLa = eu.Ficha.studying == 1;
		SairDoCorpo(eu);
		Afirmar483("(B20) O ESTUDO DE OUTRO JOGADOR para na troca de corpo, na entrada e na saida", estudava && parou && estudaLa && eu.Ficha.studying == 0
			&& outro.Ficha.studying == 0 && !_estudoG13.ContainsKey(eu.Id), $"{estudava} {parou} {estudaLa}: {eu.Ficha.studying} {outro.Ficha.studying}");
		Descansar483(eu, outro);

		// ---- O QUE ELE TROCA NO CORPO TOMADO fica no corpo tomado
		HospedarDeVez(eu, Tomado("Corcp", "Human"));
		var tinta = new Jandirus.Core.Appearance.Rgb(10, 20, 30);
		string corDele = $"{eu.Visual.CorKi}";
		CorDoKi(eu, "10,20,30");
		Afirmar483("(B21) A COR DO KI TROCADA NUM CORPO TOMADO e a do corpo, que e a que todos veem, e nao a do Neo Tuffle", PosseDoTuffleDe(eu.Id) != null
			&& eu.CorpoDaPosse?.Visual.CorKi is { } pintada && (pintada.R, pintada.G, pintada.B) == (tinta.R, tinta.G, tinta.B) && $"{eu.Visual.CorKi}" == corDele,
			$"o corpo {eu.CorpoDaPosse?.Visual.CorKi}, o Tuffle {eu.Visual.CorKi} (era {corDele})");
		string cabeloDele = $"{eu.Visual.Cabelo} {eu.Visual.CorCabelo} {eu.Visual.CorOlho}";
		string outroPenteado = Jandirus.Core.Items.CatalogoDeItens.Visual!.Cabelos.First(c => c.Nome.Length > 0 && c.Nome != eu.CorpoDaPosse!.Visual.Cabelo).Nome;
		Pentear(eu, outroPenteado + "/112233");
		TingirOsOlhos(eu, "445566");
		Afirmar483("(B25) O PENTE E A TINTA DE OLHOS NUM CORPO TOMADO mudam o corpo, e nao o Neo Tuffle", eu.CorpoDaPosse?.Visual.Cabelo == outroPenteado
			&& $"{eu.CorpoDaPosse?.Visual.CorCabelo} {eu.CorpoDaPosse?.Visual.CorOlho}" == "#112233 #445566"
			&& $"{eu.Visual.Cabelo} {eu.Visual.CorCabelo} {eu.Visual.CorOlho}" == cabeloDele, $"o corpo {eu.CorpoDaPosse?.Visual.Cabelo} "
			+ $"{eu.CorpoDaPosse?.Visual.CorCabelo} {eu.CorpoDaPosse?.Visual.CorOlho}, o Tuffle "
			+ $"{eu.Visual.Cabelo} {eu.Visual.CorCabelo} {eu.Visual.CorOlho} (era {cabeloDele})");
		List<Obra> obras = [];
		Obra maquina = PorUmLabDeBio(eu, 984_483, obras);
		maquina.Lab = 1;
		(eu.Ficha.techskill, eu.Ficha.Zeni) = (99, 5_000_000);
		(int cara, int doCorpo) = (eu.Visual.Corpo, eu.CorpoDaPosse!.Visual.Corpo);
		ComandoDeTech(eu, "androide_infinito", "");
		Afirmar483("(B22) VIRAR ANDROIDE NUM CORPO TOMADO troca a cara do corpo, e nao a do Neo Tuffle", eu.Race == "Android" && eu.Visual.Corpo == cara
			&& eu.CorpoDaPosse?.Visual.Corpo == doCorpo + 1,
			$"{eu.Race}: o corpo {eu.CorpoDaPosse?.Visual.Corpo} (era {doCorpo}), o Tuffle {eu.Visual.Corpo} (era {cara})");
		_noChao.Remove(maquina);
		SairDoCorpo(eu);

		HospedarDeVez(eu, Tomado("Frostcp", Jandirus.Core.Races.FormasDeFrost.Raca));
		string formasAntes = string.Join('|', eu.CorpoDaPosse!.Visual.FormasDeFrost), minhas = string.Join('|', eu.Visual.FormasDeFrost);
		ComandoDasFormasDoFrost(eu, "3|2|1|0|3|2|1");
		string formasDepois = string.Join('|', eu.CorpoDaPosse?.Visual.FormasDeFrost ?? []);
		Afirmar483("(B23) OS CORPOS DAS FORMAS ESCOLHIDOS NUM FROST TOMADO sao os do corpo, e nao os do Neo Tuffle", formasDepois.Length > 0
			&& formasDepois != formasAntes
			&& string.Join('|', eu.Visual.FormasDeFrost) == minhas,
			$"o corpo '{formasAntes}' -> '{formasDepois}', o Tuffle '{minhas}' -> '{string.Join('|', eu.Visual.FormasDeFrost)}'");
		SairDoCorpo(eu);

		// ---- A CRIATURA DO LABORATORIO, com o criador dentro de um corpo tomado
		HospedarDeVez(eu, Tomado("Tanquecp", "Human"));
		Obra tanque = PorUmLabDeBio(eu, 984_484, obras);
		tanque.Fornada = new Gestacao { DonoConta = eu.Conta, DonoAssinatura = eu.Assinatura, MaiorBp = 100, PrometidaEm = NowMs() - 1 };
		string meuNome = eu.Name;
		List<string> avisos = Ouvir(TickDaGestacao), deNovo = Ouvir(TickDaGestacao);
		Afirmar483("(B24) A CRIATURA DO TANQUE nao nasce com o criador dentro de um corpo tomado: ela espera, e ele le o porque uma vez so", tanque.Fornada != null
			&& eu.Name == meuNome && eu.Race == "Human" && deNovo.Count == 0
			&& avisos.Contains("a gestação terminou -- a criatura só desperta quando você estiver inteiro no seu próprio corpo."),
			$"{eu.Name} {eu.Race}: {string.Join(" / ", avisos)} | {string.Join(" / ", deNovo)}");
		tanque.Fornada = null;
		_noChao.Remove(tanque);
		Descansar483(eu, outro);
		return eu;
	}

	// ============================================================ V) o hospede escondido, a prisao, os ganchos e o save no transe
	private (ServerPlayer Eu, ServerPlayer Outro) Escondido483(MesaDeClientesCrus mesa, ClienteCruDeTeste[] c, ServerPlayer eu, ServerPlayer outro, ServerPlayer visita,
		Func<string, string, ServerPlayer> forja)
	{
		GD.Print("[corpoposse] -- V) quem so assiste de dentro do corpo tomado --");
		const string SoAssiste = "um Neo Tuffle está no seu corpo: você só assiste.";
		const string Braco = "Braco esquerdo", Perna = "Perna esquerda";
		static string Onde(ServerPlayer p) => $"{p.Zone.Name} {p.Pos.X:0},{p.Pos.Y:0}";
		static bool Falta(CombatState c, string membro) => c.Corpo.Achar(membro) is { Decepado: true };
		ServerPlayer Tomado(string nome, string raca) { ServerPlayer p = forja(nome, raca); MoveToZone(p.Id, eu.Zone, eu.Pos + new Vec2(64, 0)); return p; }
		void DePe(ServerPlayer p) { p.Ficha.KO = false; p.Combate.NocauteRestante = 0; }   // o relogio do nocaute dele corre la dentro

		// ---- OS VERBOS
		bool entrou = Entra483(eu, outro);
		DePe(outro);
		string[] gestos =
		[
			"morrer", "mente_sair", "forma", Jandirus.Core.Tech.ArmasDeFogo.VerboAtirar, Jandirus.Core.Items.Saque.Verbo, Jandirus.Core.Items.Chao.VerboPegar,
			"db_pegar", "nave_pilotar", "mundo412|",
		];
		foreach (string gesto in gestos)
		{
			string[] partes = gesto.Split('|');
			List<string> falas = Ouvir(() => Verbo(outro, partes[0], partes.Length > 1 ? "1|0|" : ""));
			Afirmar483($"(V1) O HOSPEDE ESCONDIDO nao usa o verbo '{partes[0]}': le que so assiste", entrou && falas.Count == 1 && falas[0] == SoAssiste
				&& !outro.Ficha.dead && outro.Zone.Equals(eu.Zone), string.Join(" / ", falas));
		}
		List<string> lidas = Ouvir(() => { Verbo(outro, "karma", ""); Verbo(outro, "quem", ""); Verbo(outro, "mundo412", "crise"); });
		Afirmar483("(V2) CONTROLE: o que so le continua passando", lidas.Count > 0 && !lidas.Contains(SoAssiste), $"{lidas.Count} frases");
		foreach ((string qual, Action pede) in new (string, Action)[]
		{
			("A ABA TECH", () => ComandoDeTech(outro, "construir", "")), ("OS BLOCOS", () => ComandoDeBloco(outro, Protocol.BlocoErguer, 1, 1, 0, "")),
			("A PROVA DO CARGO", () => PedirAProvaDoCargo(outro, "Earth Guardian")),
		})
		{
			List<string> falas = Ouvir(pede);
			Afirmar483($"(V12) {qual}, que tem canal proprio, tambem recusa quem so assiste", entrou && falas.Contains(SoAssiste), string.Join(" / ", falas));
		}
		Descansar483(eu, outro);
		ObraDeGracaDeTeste = true;
		try
		{
			BlocoDef parede = _blocos!.Todos.First(b => b.Classe == ClasseDeBloco.Parede);
			(int col, int lin) = RegrasDeBloco.CelulaDoCorpo(outro.Pos);
			(int X, int Y)[] vagas = [.. from dx in Enumerable.Range(-4, 9) from dy in Enumerable.Range(-4, 9) where Math.Max(Math.Abs(dx), Math.Abs(dy)) >= 3
				&& RecusaDeErguer(outro, parede, col + dx, lin + dy) == RecusaDeBloco.Pode select (col + dx, lin + dy)];
			bool Ha(int i) => BlocoEm(outro.Zone, vagas[i].X, vagas[i].Y) != null;
			bool pronto = vagas.Length > 1 && ErguerBloco(outro, parede.Numero, vagas[0].X, vagas[0].Y, "") && Entra483(eu, outro);
			DePe(outro);
			if (pronto) ComandoDeBloco(outro, Protocol.BlocoDesmanchar, vagas[0].X, vagas[0].Y, 0, "");
			Afirmar483("(V16) ...e nao desmancha nem o bloco que ele mesmo ergueu antes", pronto && Ha(0), $"{vagas.Length} vagas");
			if (pronto) ComandoDeBloco(outro, Protocol.BlocoErguer, vagas[1].X, vagas[1].Y, parede.Numero, "");
			Afirmar483("(V17) ...nem ergue outro onde caberia", pronto && !Ha(1));
			SairDoCorpo(eu);
			DePe(outro);
			if (pronto) ComandoDeBloco(outro, Protocol.BlocoErguer, vagas[1].X, vagas[1].Y, parede.Numero, "");
			bool ergueu = pronto && Ha(1);
			for (int i = 0; pronto && i < 2; i++) ComandoDeBloco(outro, Protocol.BlocoDesmanchar, vagas[i].X, vagas[i].Y, 0, "");
			Afirmar483("(V18) CONTROLE: de volta ao corpo ele ergue e desmancha os dois", ergueu && !Ha(0) && !Ha(1));
		}
		finally { ObraDeGracaDeTeste = false; }
		entrou = Entra483(eu, outro);
		DePe(outro);
		lidas = Ouvir(() => ComandoDeTech(outro, "lista", ""));
		Afirmar483("(V12b) CONTROLE: o catalogo da aba Tech ele le", !lidas.Contains(SoAssiste), string.Join(" / ", lidas));
		lidas = Ouvir(() => { Verbo(outro, "cargo_falar", "alguem me ouve?"); Verbo(outro, Jandirus.Core.Tech.Drill.VerboVer, ""); });
		Afirmar483("(V13) QUEM PERDE O CORPO NAO PERDE A BOCA: o radio dos cargos e a tela da broca respondem", lidas.Count > 0 && !lidas.Contains(SoAssiste),
			string.Join(" / ", lidas));
		List<string> semPoder = Ouvir(() => Verbo(outro, "trn_avancar", ""));
		outro.Poderes |= Protocol.Poder.Admin;
		List<string> comPoder = Ouvir(() => Verbo(outro, "trn_avancar", ""));
		outro.Poderes &= ~Protocol.Poder.Admin;
		Afirmar483("(V13b) O COMANDO DE ADMIN passa pro admin possuido, e so pra ele", semPoder.Contains(SoAssiste) && comPoder.Count > 0
			&& !comPoder.Contains(SoAssiste),
			$"{string.Join(" / ", semPoder)} || {string.Join(" / ", comPoder)}");
		SairDoCorpo(eu);
		DePe(outro);
		bool antes = outro.Knockback;
		Verbo(outro, "knockback", "");
		Afirmar483("(V3) CONTROLE: de volta ao proprio corpo ele age", outro.Knockback != antes);
		outro.Knockback = antes;

		// ---- A MORTE QUE NAO PASSA PELO VERBO (o Deus da Destruicao, quando o ultimo Kaioshin cai)
		Entra483(eu, outro);
		outro.Combate.Morrer(ignorarSeguro: true);
		TickDasPosses();
		ZoneKey alem = ZoneKey.Premade("Afterlife");
		bool expulso = PosseDoTuffleDe(eu.Id) == null && outro.Ficha.dead && !outro.Ficha.KO && outro.PossuidoPor == 0;
		MoveToZone(outro.Id, alem, PontoDeNascimento(alem));
		TickDasPosses();
		Afirmar483("(V4) O HOSPEDE QUE MORRE LA DENTRO leva o corpo com ele: o Tuffle sai, e a alma nao e puxada de volta do Enma", expulso && outro.Zone.Equals(alem),
			$"posse {PosseDoTuffleDe(eu.Id) != null}, morto {outro.Ficha.dead}, KO {outro.Ficha.KO}; {Onde(outro)}");

		// ---- A IA QUE O DIRIGE (o Majin que enlouquece la dentro)
		entrou = Entra483(eu, outro);
		DePe(outro);
		TomarAsRedeasDaLoucura(outro);
		bool louco = outro.CerebroDaPosse != null;
		TickDosCorposSemDono(Protocol.TickSeconds);
		bool agiu = _dirigidos.Contains(outro);
		SairDoCorpo(eu);
		DePe(outro);
		TickDosCorposSemDono(Protocol.TickSeconds);
		Afirmar483("(V15) O HOSPEDE LOUCO, dirigido pela IA, nao luta de dentro do Neo Tuffle: ela so o retoma quando ele volta ao proprio corpo", entrou && louco
			&& !agiu && _dirigidos.Contains(outro), $"{entrou} {louco}: la dentro {agiu}, fora {_dirigidos.Contains(outro)}");
		DevolverAsRedeas(outro);

		// ---- QUEM VARRE O LUGAR NAO O CONTA
		Entra483(eu, outro);
		MoveToZone(visita.Id, eu.Zone, eu.Pos + new Vec2(ZoneCollision.TileSize, 0));
		DePe(visita);
		ServerPlayer? ninguem = CaidoPerto(eu);
		visita.Combate.Nocautear(600);
		Afirmar483("(V5) REVISTAR UM CAIDO de dentro do corpo tomado acha o caido, e nao o proprio hospede", outro.Ficha.KO && ninguem == null
			&& CaidoPerto(eu) == visita,
			$"{ninguem?.Name ?? "ninguem"}; {CaidoPerto(eu)?.Name ?? "ninguem"}");
		DePe(visita);
		List<string> dna = Ouvir(() => ExtrairDna(eu, Jandirus.Core.Items.CatalogoDeItens.Get(Jandirus.Core.Items.TechDeBolso.ContainerDeDna)!));
		Afirmar483("(V6) O RECIPIENTE DE DNA tambem nao", dna.Contains("não há ninguém caído ao seu alcance: o doador precisa estar nocauteado, ao seu lado."),
			string.Join(" / ", dna));

		FichaDaPatrulha crime = FichaDe(outro);
		(crime.Pontos, outro.UltimoAgressor) = (1e9, visita.Id);
		List<string> chamada = Ouvir(() => ChamarAPatrulha(visita));
		bool procurado = NivelDeProcurado(outro) > 0;
		crime.Pontos = 0;
		Afirmar483("(V7) A PATRULHA nao recolhe o procurado que esta dentro do Neo Tuffle", procurado && crime.PresoAte == 0
			&& chamada.Exists(f => f.StartsWith("não há nenhum procurado desmaiado", StringComparison.Ordinal)), string.Join(" / ", chamada));
		crime.PresoAte = NowMs() + 3_600_000;
		TickDaPatrulha();
		bool ficou = outro.Zone.Equals(eu.Zone);
		SairDoCorpo(eu);
		TickDaPatrulha();
		Afirmar483("(V7b) ...nem puxa de la quem cumpre pena: leva quando ele volta ao proprio corpo", ficou && NaZonaDaPrisao(outro.Zone), $"{ficou}; {Onde(outro)}");
		crime.PresoAte = 0;

		Entra483(eu, outro);
		_portais.Add(new PortalDaDeadZone { Zona = eu.Zone, Pos = eu.Pos, Vida = 100, BpDeQuemAbriu = 1e30 });
		PassoDosPortais();
		_portais.Clear();
		Afirmar483("(V8) A FENDA DA DEAD ZONE suga o Neo Tuffle, e nao o hospede", eu.Selo.Preso && !outro.Selo.Preso, $"{eu.Selo.Preso} {outro.Selo.Preso}");
		if (eu.Selo.Preso) SoltarDoSelo(eu, "bancada");
		if (outro.Selo.Preso) SoltarDoSelo(outro, "bancada");

		TickDasPosses();
		Selar(outro, 1e30, 0, 0);
		TickDasPosses();
		bool junto = outro.Selo.Preso && outro.Zone.Equals(eu.Zone);
		PassoDaFuga();
		junto &= outro.Zone.Equals(eu.Zone);
		SairDoCorpo(eu);
		PassoDaFuga();
		Afirmar483("(V14) O HOSPEDE QUE AINDA CUMPRE UM SELO nao e puxado de dentro do Neo Tuffle: volta pra la quando ele o larga", junto
			&& outro.Zone.Equals(ZonaDosSelados),
			$"{junto}; {Onde(outro)}");
		SoltarDoSelo(outro, "bancada");
		Entra483(eu, outro);
		int cx = (int)(eu.Pos.X / ZoneCollision.TileSize), cy = (int)(eu.Pos.Y / ZoneCollision.TileSize);
		var arena = new Arena(cx - 6, cy - 6, cx + 6, cy + 6);
		foreach ((string qual, Action varre) in new (string, Action)[]
		{
			("de artes marciais", () => { _lutadorDaVezA = eu.Id; FecharAArena(new TorneioVivo { Zona = eu.Zone, Arena = arena }); _lutadorDaVezA = 0; }),
			("do Cell", () => EsvaziarAArena(new TorneioDoCellVivo { Zona = eu.Zone, Arena = arena, Desafiante = eu.Id })),
		})
		{
			MoveToZone(visita.Id, eu.Zone, eu.Pos + new Vec2(ZoneCollision.TileSize, 0));
			outro.Pos = eu.Pos;
			varre();
			Afirmar483($"(V9) A ARENA DO TORNEIO {qual} tira quem se mete, e nao o hospede de quem luta", !arena.ContemEm(visita.Pos) && outro.Pos.Equals(eu.Pos),
				$"visita {Onde(visita)}; hospede {Onde(outro)}; lutador {Onde(eu)}");
		}

		MoveToZone(visita.Id, eu.Zone, eu.Pos + new Vec2(ZoneCollision.TileSize, 0));
		outro.Pos = eu.Pos;
		DePe(outro);
		DePe(visita);
		var doCell = new TorneioDoCellVivo { Zona = eu.Zone, Arena = arena };
		List<ServerPlayer> plateiaDoCell = Plateia(doCell);
		ProximoDesafiante(doCell);
		Afirmar483("(V9b) O CELL tambem nao o conta: nem na plateia, nem na fila de quem vai desafia-lo", plateiaDoCell.Contains(visita) && !plateiaDoCell.Contains(outro)
			&& doCell.NaArenaDesde.ContainsKey(eu.Id) && !doCell.NaArenaDesde.ContainsKey(outro.Id),
			$"plateia {string.Join(",", plateiaDoCell.Select(p => p.Name))}; na arena {string.Join(",", doCell.NaArenaDesde.Keys)} (hospede {outro.Id})");

		ZoneCollision ceu = MapaDaZonaOuCatalogo(alem)!;
		Vec2? nuvem = null;
		for (int y = 4; y < ceu.Height - 4 && nuvem == null; y++)
			for (int x = 4; x < ceu.Width - 4 && nuvem == null; x++)
				if (MoveRules.NaNuvem(ceu, new Vec2((x + 0.5f) * ZoneCollision.TileSize, (y + 0.5f) * ZoneCollision.TileSize)))
					nuvem = new Vec2((x + 0.5f) * ZoneCollision.TileSize, (y + 0.5f) * ZoneCollision.TileSize);
		(ZoneKey casa, Vec2 lugar) = (eu.Zone, eu.Pos);
		if (nuvem is { } alto) MoveToZone(eu.Id, alem, alto);
		TickDasPosses();
		DePe(outro);
		foreach (ServerPlayer p in new[] { eu, outro }) _acabouDeAtravessar.Remove(p.Id);
		eu.Ficha.KO = true;   // o Tuffle nao cai (no jogo ele voa): o que se mede e o hospede, que nao voa
		TickDasNuvens();
		eu.Ficha.KO = false;
		Afirmar483("(V10) O TUFFLE QUE PASSA POR CIMA DE UMA NUVEM nao derruba o hospede", nuvem != null && outro.Zone.Equals(alem), Onde(outro));
		MoveToZone(eu.Id, casa, lugar);

		// ---- O PRESO DA SALA DO TEMPO
		ZoneKey sala = ZoneKey.Premade(ZonaDaSala);
		MoveToZone(eu.Id, sala, PontoDeNascimento(sala));
		TickDasPosses();
		outro.SalaPreso = true;
		ServerPlayer? carga = PresoQueEsteCorpoCarrega(eu);
		outro.SalaPreso = false;
		Afirmar483("(V11) O PRESO DA SALA DO TEMPO nao sai de la dentro do Neo Tuffle", carga == outro && PresoQueEsteCorpoCarrega(eu) == null, carga?.Name ?? "ninguem");
		MoveToZone(eu.Id, casa, lugar);
		Descansar483(eu, outro);

		// ============================ S) quem sai de dentro de um corpo preso
		ServerPlayer majin = forja("Celacp", "Majin");
		foreach ((string onde, Action prende, Func<ServerPlayer, bool> saiu, Action solta) in Prisoes483(eu, majin))
		{
			entrou = Entra483(eu, outro);
			prende();
			TickDasPosses();
			bool preso = PrisaoDeUmSo(eu.Zone) && outro.Zone.Equals(eu.Zone);
			SairDoCorpo(eu);
			Afirmar483($"(S1) O CORPO TOMADO PRESO {onde}: quando o Tuffle o larga, o hospede sai de la, e o Tuffle fica", entrou && preso && PrisaoDeUmSo(eu.Zone)
				&& !PrisaoDeUmSo(outro.Zone) && saiu(outro), $"{preso}; {Onde(outro)}; o Tuffle em {eu.Zone.Name}");
			solta();
			Descansar483(eu, outro);
		}
		MoveToZone(majin.Id, eu.Zone, eu.Pos);
		SelarNoMajin(majin, eu);
		SelarNoMajin(majin, outro);
		outro.Combate.Nocautear(600);
		CravarPosicao(eu, outro.Pos);
		Possuir(eu);
		entrou = PosseDoTuffleDe(eu.Id) != null && InteriorDoMajin.EhOInterior(eu.Zone);
		SairDoCorpo(eu);
		Afirmar483("(S4) O HOSPEDE QUE TAMBEM FOI ENGOLIDO continua dentro do Majin quando o Tuffle o larga la", entrou && outro.Zone.Equals(InteriorDoMajin.De(majin.Id))
			&& AbsorvidosPor(majin.Id).Any(r => r.Quem == outro.Id), $"{entrou}; {Onde(outro)}");
		CuspirTodosDoMajin(majin.Id, "");
		Descansar483(eu, outro);
		MoveToZone(majin.Id, eu.Zone, eu.Pos);
		SelarNoMajin(majin, outro);
		Selar(majin, 1e30, 0, 0);
		bool levado = InteriorDoMajin.EhOInterior(outro.Zone) && EhOSelo(majin.Zone);
		CuspirTodosDoMajin(majin.Id, "");
		Afirmar483("(S5) QUEM ESTAVA DENTRO DE UM MAJIN SELADO sai no mundo, e nao no selo dele", levado && !PrisaoDeUmSo(outro.Zone), $"{levado}; {Onde(outro)}");
		SoltarDoSelo(majin, "bancada");
		TirarCorpoIc(majin);

		foreach (bool morre in new[] { false, true })
		{
			(ZoneKey z, Vec2 v) = (eu.Zone, eu.Pos);
			entrou = Entra483(eu, outro);
			MoveToZone(eu.Id, ZonaDoEspaco, new Vec2(500, 500));
			TickDasPosses();
			bool foi = Espaco.EhEspaco(outro.Zone) && !RespiraNoVacuo(outro);
			if (morre) { outro.Combate.Morrer(ignorarSeguro: true); TickDasPosses(); } else SairDoCorpo(eu);
			Afirmar483(morre ? "(S3b) ...e o que MORRE la dentro fica onde o corpo dele caiu, como todo morto"
				: "(S3) O CORPO TOMADO QUE O TUFFLE LARGA NO ESPACO: o hospede que nao respira la acorda no berco", entrou && foi && PosseDoTuffleDe(eu.Id) == null
				&& Espaco.EhEspaco(outro.Zone) == morre && outro.Ficha.dead == morre, Onde(outro));
			MoveToZone(eu.Id, z, v);
			Descansar483(eu, outro);
		}
		(ZoneKey zNucleo, Vec2 vNucleo) = (eu.Zone, eu.Pos);
		entrou = Entra483(eu, outro);
		MoveToZone(eu.Id, ZonaDoEspaco, new Vec2(500, 500));
		TickDasPosses();
		Func<CombatState, bool>? nega = outro.Combate.NegarMorte;
		outro.Combate.NegarMorte = _ => true;   // o nucleo do bio-androide, a ressurreicao do Lendario
		eu.Combate.Morrer(ignorarSeguro: true);
		TickDasPosses();
		outro.Combate.NegarMorte = nega;
		Afirmar483("(S3c) ...mas o que a morte poupou, vivo e caido no vacuo, acorda no berco", entrou && PosseDoTuffleDe(eu.Id) == null && !outro.Ficha.dead
			&& outro.Ficha.KO && !Espaco.EhEspaco(outro.Zone), $"{entrou} morto {outro.Ficha.dead} KO {outro.Ficha.KO}; {Onde(outro)}");
		MoveToZone(eu.Id, zNucleo, vNucleo);
		entrou = Entra483(eu, outro);
		ZoneKey vegeta = ZoneKey.Premade("Vegeta");
		ChaveDePlaneta daVegeta = ChaveDePlaneta.Da(vegeta)!.Value;
		MoveToZone(eu.Id, vegeta, PontoDeNascimento(vegeta));
		TickDasPosses();
		_mortos.Por(new EstadoDaMorte { Chave = daVegeta.Texto, Nome = vegeta.Name, Fase = FaseDaMorte.Destruido, Motivo = "bancada do corpo e da posse" });
		try { eu.Combate.Morrer(ignorarSeguro: true); TickDasPosses(); } finally { _mortos.Tirar(daVegeta); }
		Afirmar483("(S6) O PLANETA EXPLODE COM O CORPO TOMADO NELE: o hospede morre com ele, e o Neo Tuffle sobe pro espaco, como quem sobrou", entrou
			&& PosseDoTuffleDe(eu.Id) == null && outro.Ficha.dead && !eu.Ficha.dead && Espaco.EhEspaco(eu.Zone),
			$"{entrou}; o Tuffle em {Onde(eu)}, o hospede em {Onde(outro)}");
		MoveToZone(eu.Id, zNucleo, vNucleo);
		Descansar483(eu, outro);
		outro = Relogar483(mesa, c[1], Contas483[1], s => (s.Zona, s.ZonaTipo, s.ZonaSeed, s.Selo) = (ZonaDosSelados.Name, ZonaDosSelados.Kind, ZonaDosSelados.Seed,
			null));
		Afirmar483("(S2) QUEM JA TINHA FICADO TRANCADO NO SELO SEM ESTAR SELADO sai de la no proximo login", !EhOSelo(outro.Zone) && !outro.Selo.Preso, Onde(outro));

		// ============================ H) os ganchos que todo corpo tem
		ServerPlayer rabudo = Tomado("Caudacp", "Saiyan"), nucleo = Tomado("Desfazcp", "Majin");
		entrou = EntraNele483(eu, outro, visita, rabudo);
		MoveToZone(visita.Id, eu.Zone, eu.Pos);
		(eu.Ficha.SaiyanLineage, eu.Ficha.BP) = ("", 1e6);   // acima dos 20 mil, o rabo de quem nao e Primal nao volta
		BodyPart? rabo = eu.Combate.Corpo.Achar(Jandirus.Core.Races.RaboDoSaiyajin.Membro);
		List<string> perda = Ouvir(() => { if (rabo != null) eu.Combate.Arrancar(rabo); });
		Afirmar483("(H7) O MEMBRO ARRANCADO DO CORPO TOMADO: quem dirige le o que perdeu, e quem ve le o nome do corpo", entrou && rabo is { Decepado: true }
			&& perda.Exists(f => f.Contains(rabudo.Name, StringComparison.Ordinal)) && perda.Exists(f => !f.Contains(rabudo.Name, StringComparison.Ordinal))
			&& !perda.Exists(f => f.Contains(eu.Name, StringComparison.Ordinal)), string.Join(" / ", perda));
		bool praSempre = rabo is { Perdido: true };
		SaiDele483(eu, rabudo);
		BodyPart? doDono = rabudo.Combate.Corpo.Achar(Jandirus.Core.Races.RaboDoSaiyajin.Membro);
		Afirmar483("(H7b) ...o rabo que se foi pra sempre la dentro segue perdido no dono do corpo, com o treino de quem nao tem rabo", praSempre
			&& doDono is { Decepado: true, Perdido: true, FeridaAberta: > 0 } && Math.Abs(rabudo.Ficha.tailgain - 1.25) < 1e-9,
			$"{praSempre}; {doDono?.Decepado} {doDono?.Perdido} {doDono?.FeridaAberta:0}, treino x{rabudo.Ficha.tailgain:0.##}");
		entrou = EntraNele483(eu, outro, visita, rabudo);
		doDono = eu.Combate.Corpo.Achar(Jandirus.Core.Races.RaboDoSaiyajin.Membro);
		Afirmar483("(H7c) ...e quem o toma de novo recebe o corpo assim", entrou && doDono is { Decepado: true, Perdido: true, FeridaAberta: > 0 });
		SaiDele483(eu, rabudo);

		entrou = EntraNele483(eu, outro, visita, nucleo);
		BodyPart doMajin = eu.Combate.Corpo.Achar(Braco)!;
		(doMajin.Decepado, doMajin.Vida) = (true, 0);
		eu.Combate.Desfazer();
		TickDasPosses();
		entrou &= PosseDoTuffleDe(eu.Id) == null && nucleo.Ficha.KO && nucleo.Combate.Desfeito && Falta(nucleo.Combate, Braco);
		nucleo.Combate.Levantar();
		Afirmar483("(H1c) O MAJIN DESFEITO COM O TUFFLE DENTRO se refaz inteiro ao acordar", entrou && !nucleo.Ficha.KO && !Falta(nucleo.Combate, Braco),
			$"{entrou} KO {nucleo.Ficha.KO}, sem o braco {Falta(nucleo.Combate, Braco)}");
		doMajin = nucleo.Combate.Corpo.Achar(Braco)!;
		(doMajin.Decepado, doMajin.Vida) = (true, 0);
		nucleo.Combate.Desfazer();
		entrou = EntraNele483(eu, outro, visita, nucleo) && nucleo.Combate.Desfeito;
		SaiDele483(eu, nucleo);
		entrou &= PosseDoTuffleDe(eu.Id) == null && nucleo.Ficha.KO && Falta(nucleo.Combate, Braco);
		bool segue = nucleo.Combate.Desfeito;
		nucleo.Combate.Levantar();
		Afirmar483("(H1d) O MAJIN QUE JA ESTAVA EM PEDACOS quando foi tomado sai assim, intocavel no chao, e se refaz inteiro ao acordar", entrou && segue
			&& !nucleo.Ficha.KO && !Falta(nucleo.Combate, Braco), $"{entrou} desfeito {segue}, KO {nucleo.Ficha.KO}, sem o braco {Falta(nucleo.Combate, Braco)}");
		nucleo.Peer = null;

		Descansar483(eu, outro);
		HospedarDeVez(eu, Tomado("Nucleocp", "Majin"));
		MoveToZone(visita.Id, eu.Zone, eu.Pos);
		Afirmar483("(H1) A COPIA DE UM MAJIN morre pro ki, e se desfaz pro resto, como todo Majin", eu.Combate.QuandoONucleoCede(porKi: true) == FimDoNucleo.Morre
			&& eu.Combate.QuandoONucleoCede(porKi: false) == FimDoNucleo.SeDesfaz,
			$"ki {eu.Combate.QuandoONucleoCede(true)}, soco {eu.Combate.QuandoONucleoCede(false)}");
		List<string> pedacos = Ouvir(eu.Combate.Desfazer);
		Afirmar483("(H1b) ...ele le que se desfez, e quem ve le o nome do corpo", pedacos.Exists(f => f.StartsWith("seu corpo se desfaz em pedaços",
			StringComparison.Ordinal))
			&& pedacos.Contains("Nucleocp se desfaz em pedaços!") && !pedacos.Exists(f => f.Contains(eu.Name, StringComparison.Ordinal)),
			string.Join(" / ", pedacos));
		eu.Combate.Curar();
		DePe(eu);
		eu.ModoDeus = true;
		bool deus = eu.Combate.Blindado;
		eu.ModoDeus = false;
		Afirmar483("(H2) O MODO DEUS vale no corpo tomado", deus && !eu.Combate.Blindado, $"{deus} {eu.Combate.Blindado}");
		MoveToZone(outro.Id, eu.Zone, eu.Pos);
		MoveToZone(visita.Id, eu.Zone, eu.Pos);
		(_lutadorDaVezA, _lutadorDaVezB) = (eu.Id, visita.Id);
		(bool deFora, bool doRival) = (eu.Combate.IntocavelPara(outro.Combate), eu.Combate.IntocavelPara(visita.Combate));
		(_lutadorDaVezA, _lutadorDaVezB) = (0, 0);
		Afirmar483("(H3) NA LUTA DO TORNEIO ele so apanha do adversario", deFora && !doRival, $"de fora {deFora}, do rival {doRival}");
		var pod = new Nave { Id = _proximaNaveId++, Tipo = "Spacepod", PilotoId = eu.Id };
		_naves.Add(pod);
		bool casco = eu.Combate.Blindado;
		_naves.Remove(pod);
		Afirmar483("(H4) O CASCO DA NAVE protege quem pilota", casco && !eu.Combate.Blindado, $"{casco} {eu.Combate.Blindado}");
		eu.Observador422 = true;
		MoveToZone(eu.Id, Arenas422.Zona(true), Arenas422.Centro(true));
		bool plateia = eu.Combate.Blindado;
		eu.Observador422 = false;
		Afirmar483("(H6) A PLATEIA DA ARENA DO BABIDI nao apanha", plateia && !eu.Combate.Blindado, $"{plateia} {eu.Combate.Blindado}; {Onde(eu)}");
		ZoneKey terra = ZoneKey.Premade("Earth");
		MoveToZone(eu.Id, terra, PontoDeNascimento(terra));
		ZonaSeguraNaBancadaDeTeste = true;
		try
		{
			bool deVez = eu.Combate.Intocavel;
			SairDoCorpo(eu);
			Entra483(eu, outro);
			eu.Pos = PontoDeNascimento(terra);
			Afirmar483("(H5) A ZONA SEGURA vale no hospedeiro permanente -- e segue sem valer na posse comum, que prende alguem", deVez && NaZonaSegura(eu)
				&& PosseDoTuffleDe(eu.Id) is { Permanente: false } && !eu.Combate.Intocavel, $"{deVez}; na comum {eu.Combate.Intocavel}");
		}
		finally { ZonaSeguraNaBancadaDeTeste = false; }
		Descansar483(eu, outro);

		// ============================ D) o servidor que cai com ele meditando no hospedeiro permanente
		HospedarDeVez(eu, Tomado("Sonhocp", "Human"));
		BodyPart perna = eu.Combate.Corpo.Achar(Perna)!;   // a copia perdeu a perna de verdade...
		(perna.Decepado, perna.Vida) = (true, 0);
		eu.Ficha.med = true;
		EntrarNaMente(eu);
		bool sonha = NaMente(eu) && eu.BonecoLargado != null;
		BodyPart braco = eu.Combate.Corpo.Achar(Braco)!;   // ...e o braco, so no sonho
		(braco.Decepado, braco.Vida) = (true, 0);
		Persistir(eu);
		CharacterSave meio = mesa.NoDisco(Contas483[0])!;
		double kiDele = PosseDoTuffleDe(eu.Id)!.FichaDoTuffle.Ki;
		eu = Relogar483(mesa, c[0], Contas483[0], s =>
		{
			(s.Transe, s.Hospedeiro, s.Membros, s.Ficha) = (meio.Transe, meio.Hospedeiro, meio.Membros, meio.Ficha);
			(s.Zona, s.ZonaTipo, s.ZonaSeed, s.X, s.Y) = (meio.Zona, meio.ZonaTipo, meio.ZonaSeed, meio.X, meio.Y);
		});
		CombatState? doTuffle = PosseDoTuffleDe(eu.Id)?.CombateDoTuffle;
		Afirmar483("(D1) O SERVIDOR QUE CAI COM ELE NA MENTE: a copia volta sem a perna que perdeu, e com o braco perdido so no sonho", sonha && meio.Transe != null
			&& !NaMente(eu)
			&& Falta(eu.Combate, Perna) && !Falta(eu.Combate, Braco),
			$"{sonha}, transe {meio.Transe != null}; perna {Falta(eu.Combate, Perna)}, braco {Falta(eu.Combate, Braco)}");
		Afirmar483("(D2) ...e o corpo dele volta inteiro, sem as feridas da copia", doTuffle != null && !Falta(doTuffle, Perna) && !Falta(doTuffle, Braco)
			&& Math.Abs(PosseDoTuffleDe(eu.Id)!.FichaDoTuffle.Ki / kiDele - 1) < 0.02,
			$"{doTuffle != null}, Ki {PosseDoTuffleDe(eu.Id)?.FichaDoTuffle.Ki:0} (era {kiDele:0})");
		Descansar483(eu, outro);
		return (eu, outro);
	}

	private void Traducao483()
	{
		var t = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
		foreach (string pt in new[]
		{
			"este corpo não é seu: dentro dele não há fusão Namekuseijin.",
			"quem está dentro desse corpo não é um Namekuseijin: a fusão não acontece.",
			"aqui dentro o controle não troca de mãos.",
			"seu outro lado não respira no espaço: pouse antes de passar o controle.",
			"um Neo Tuffle está no seu corpo: você só assiste.",
			"voce se parte em dois de novo (o corpo fundido caiu).",
			"voce volta a ter corpo proprio (um dos dois foi levado).",
			"Kaioshin morreu -- e você é expulso do corpo dele.",
			"seu outro lado está lutando na mente dele: espere a luta acabar pra passar o controle.",
		})
		{
			string en = t.Traduzir(pt);
			Afirmar483($"(T) em ingles: {pt[..Math.Min(pt.Length, 60)]}", en != pt && !t.ParecePortugues(en), en);
		}
	}
}
