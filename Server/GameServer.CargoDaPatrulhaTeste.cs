using Godot;
using Jandirus.Core.Items;
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// ============================ BANCADA DO CARGO DA PATRULHA (`--cargopgteste`, 2026-10-31, o pedido 198i) ============================
/// Headless e com `--host` (o host e o candidato). Roda inteira no primeiro login: o tique da Patrulha (que carrega o do cargo) e chamado a
/// mao, e o relogio anda pelo `AdiantoDoRelogioDeTeste`. Familias:
///   K1. os requisitos: BP abaixo de 50 mil, karma zero e ficha de procurado recusam; cumpridos, ele entra e ganha o scouter (o radio);
///   K2. a primeira missao, sem procurado localizado: um foragido NPC num planeta com povo, longe dele -- e o fio do Nav leva o endereco;
///   K3. ele chega ao planeta e o foragido nasce; K4. derrotado pelo membro, a missao e cumprida (zeni e karma da Patrulha) e vem outra;
///   K5. com um procurado localizado (denunciado), a missao e ir atras dele; entregue pelo membro, cumprida;
///   K6. o membro que vira procurado e expulso; K7. sair deixa o cargo; K8. os verbos cabem no fio;
///   K9. (o pedido 200) o vilao pos-saga que invade vira a missao do membro (o aviso e dele so, e o fio do Nav leva o planeta); K9b. sem
///       missao, a primeira que vem e a do vilao; K9c. (o pedido 206) passados os dois dias sem luta ele some, e a Patrulha perde o rastro;
///       K9c2. a missao que vem nao e contra o sumido; K9c3. dias depois ele ataca outro planeta, e a missao volta; K9d. derrotado pelo
///       membro, a missao paga o zeni do vilao; K9e. e o jornal conta a derrota uma vez so, com o cargo.
///   K10. (2026-12-05, o pedido 290) a Patrulha na aba Cargos, medida no `S2C.Cargos` que sai (a `EscutaDeCargos`) e desmontada pelo LEITOR
///       DO CLIENTE (`GameClient.LerAPatrulhaDaAba`): quem sai some da lista; quem nao pode entrar recebe o porque; os tronos ficam byte a
///       byte; entrar pelo verbo do botao poe o nome na lista sem Espirito nenhum; outro jogador que entra/sai chega a aba de quem esta no
///       jogo; e a lista grande e cortada com o total (nenhum nome chega vazio). (2026-12-06, a revisao) K10i/K10h: o personagem apagado
///       que nao era membro some calado, e o que era some da aba de quem esta no jogo; K10j: o corpo sem conexao nao monta o pacote.
/// ===============================================================================================================================
/// </summary>
public sealed partial class GameServer
{
	private bool _cargoPgDeTeste;

	/// <summary>(bancada) o fio de cada `S2C.MissaoDaPatrulha` que saiu, por destinatario. Nulo em jogo.</summary>
	internal static List<(int Para, byte[] Fio)>? EscutaDaMissao;

	private void RodarBancadaDoCargoDaPatrulha(ServerPlayer pl)
	{
		GD.Print("\n===== BANCADA DO CARGO DA PATRULHA =====");
		int ok = 0, falhou = 0;
		void Checa(string nome, bool cond, string detalhe = "")
		{
			if (cond) { ok++; GD.Print($"  OK   {nome}"); }
			else { falhou++; GD.PrintErr($"  FALHA {nome}   {detalhe}"); }
		}
		bool Ouviu(string trecho) => EscutaDeAvisos?.Any(a => a.Contains(trecho, StringComparison.Ordinal)) ?? false;
		string Ultimos() => string.Join(" | ", (EscutaDeAvisos ?? []).TakeLast(3));
		const int T = ZoneCollision.TileSize;
		ZoneKey terra = ZoneKey.Premade("Earth");
		long adiantoAntes = AdiantoDoRelogioDeTeste;
		double bpAntes = pl.Ficha.BP, zeniAntes = pl.Ficha.Zeni;
		int karmaAntes = pl.Karma;
		var forjados = new List<ServerPlayer>();

		EscutaDeAvisos = [];
		EscutaDaMissao = [];
		PatrulhaVeCorpoSemTelaDeTeste = true;
		SorteioDaMissaoDeTeste = 1;
		try
		{
			MoveToZone(pl.Id, terra, PontoDeNascimento(terra) + new Vec2(30 * T, 18 * T));
			GarantirAPatrulha();

			// ============================ K1. os requisitos
			pl.Ficha.BP = PatrulhaGalactica.BpParaEntrar - 1;
			pl.Karma = 10;
			Verbo(pl, VerboEntrar, "");
			bool recusouPeloBp = !MembroDaPatrulha(pl) && Ouviu("só aceita quem tem");
			pl.Ficha.BP = PatrulhaGalactica.BpParaEntrar + 1000;
			pl.Karma = 0;
			Verbo(pl, VerboEntrar, "");
			bool recusouPeloKarma = !MembroDaPatrulha(pl) && Ouviu("karma limpo");
			pl.Karma = 10;
			for (int i = 0; i < (int)PatrulhaGalactica.Limiares[0]; i++) CrimeContraOPovo(pl, "Earth", false);
			Verbo(pl, VerboEntrar, "");
			bool recusouOProcurado = !MembroDaPatrulha(pl) && Ouviu("não aceita um procurado");
			if (FichaOuNulo(pl) is { } limpa) ZerarOsCrimes(limpa);
			int scoutersAntes = pl.Mochila.Quantos(CatalogoDeItens.Scouter);
			EscutaDeAvisos.Clear();
			Verbo(pl, VerboEntrar, "");
			Checa("(o pedido 198i) K1. **OS REQUISITOS DO CARGO**: BP abaixo de 50 mil, karma zero e procurado sao recusados; cumpridos, ele entra e "
				  + "ganha o scouter (o radio da Patrulha)", recusouPeloBp && recusouPeloKarma && recusouOProcurado && MembroDaPatrulha(pl)
					 && pl.Mochila.Quantos(CatalogoDeItens.Scouter) == scoutersAntes + 1 && Ouviu("bem-vindo à Patrulha"),
				  $"bp={recusouPeloBp} karma={recusouPeloKarma} procurado={recusouOProcurado} membro={MembroDaPatrulha(pl)}; {Ultimos()}");

			// ============================ K2. a primeira missao: o foragido
			MissaoDaPatrulha? m = FichaOuNulo(pl)?.Missao;
			(bool membro, bool tem, bool naCarta, int sx, int sy, int k, ulong semente) fio = LerOFioDaMissao(EscutaDaMissao.LastOrDefault(x => x.Para == pl.Id).Fio);
			PlanetaNoEspaco? peloFio = fio.naCarta && Sistemas.Do(SeedDoUniverso, fio.sx, fio.sy) is { } sistema && fio.k < sistema.Orbitas
				? sistema.Planeta(fio.k) : null;
			Checa("(o pedido 198i) K2. **A PRIMEIRA MISSAO, SEM PROCURADO LOCALIZADO: UM FORAGIDO NPC** num planeta com povo, longe dele -- e o fio do "
				  + "botao do Nav leva o endereco desse planeta na carta", m is { Tipo: MissaoForagido } && !m.Zona.Equals(pl.Zone) && RecebeVilao(m.Zona)
					 && fio.membro && fio.tem && peloFio is { } p && p.Seed == fio.semente && Espaco.ZonaDe(p).Equals(m.Zona),
				  $"missao {m?.Tipo} em {m?.ZonaNome}; fio membro={fio.membro} tem={fio.tem} carta={fio.naCarta} -> {peloFio?.Nome}");

			// ============================ K3. o foragido nasce quando ele chega
			if (m != null) MoveToZone(pl.Id, m.Zona, PontoDeNascimento(m.Zona) + new Vec2(30 * T, 18 * T));
			EscutaDeAvisos.Clear();
			TickDaPatrulha();
			ServerPlayer? foragido = m == null ? null : _players.GetValueOrDefault(m.Npc);
			Checa("(o pedido 198i) K3. **NO PLANETA DA MISSAO, O FORAGIDO NASCE** (o vilao avulso) e o membro sabe pra que lado",
				  foragido != null && foragido.Zone.Equals(pl.Zone) && Ouviu("o foragido"), $"npc #{m?.Npc}; {Ultimos()}");

			// ============================ K4. derrotado, a missao e cumprida
			double zeni = pl.Ficha.Zeni;
			int karma = pl.Karma;
			EscutaDeAvisos.Clear();
			if (foragido != null)
			{
				foragido.Ficha.KO = true;
				AoPerderALuta(foragido, pl, morreu: false);
			}
			MissaoDaPatrulha? depois = FichaOuNulo(pl)?.Missao;
			Checa("(o pedido 198i) K4. **O FORAGIDO DERROTADO PELO MEMBRO CUMPRE A MISSAO**: o zeni e o karma da Patrulha (alem do premio do vilao), e "
				  + "vem outra missao", Ouviu("MISSÃO CUMPRIDA") && pl.Ficha.Zeni >= zeni + PatrulhaGalactica.ZeniDaMissao
					 && pl.Karma >= karma + PatrulhaGalactica.KarmaDaMissao && depois != null && depois != m,
				  $"zeni {zeni:N0} -> {pl.Ficha.Zeni:N0}, karma {karma} -> {pl.Karma}; {Ultimos()}");

			// ============================ K5. o procurado localizado
			var foragidoJogador = new ServerPlayer
			{
				Id = _nextId++, Peer = null, Name = "bancada: o procurado", Race = "Saiyan", Genero = "Male", Idade = 25, Zone = pl.Zone,
				Pos = pl.Pos + new Vec2(2 * T, 0), Conta = "bancada_cargopg_procurado", Slot = 0,
				Ficha = new Jandirus.Core.Stats.Fighter { Race = "Saiyan", BP = 5000 }, Livro = new Jandirus.Core.Skills.SkillBook(),
			};
			foragidoJogador.Ficha.Class = "Normal";
			PorNoMundo(foragidoJogador);
			forjados.Add(foragidoJogador);
			for (int i = 0; i < (int)PatrulhaGalactica.Limiares[0]; i++) CrimeContraOPovo(foragidoJogador, pl.Zone.Name, false);
			FichaDe(foragidoJogador).Avistado.Add(ChaveDoAvistamento(foragidoJogador.Zone));   // denunciado aqui
			if (FichaOuNulo(pl) is { } fm) fm.Missao = null;
			Verbo(pl, VerboMissao, "");
			MissaoDaPatrulha? atras = FichaOuNulo(pl)?.Missao;
			bool missaoDeProcurado = atras is { Tipo: MissaoProcurado } && atras.Alvo == foragidoJogador.Assinatura && atras.Zona.Equals(foragidoJogador.Zone);
			zeni = pl.Ficha.Zeni;
			karma = pl.Karma;
			foragidoJogador.Ficha.KO = true;
			foragidoJogador.UltimoAgressor = pl.Id;
			EscutaDeAvisos.Clear();
			Verbo(pl, VerboChamar, "");
			Checa("(o pedido 198i) K5. **COM UM PROCURADO LOCALIZADO, A MISSAO E IR ATRAS DELE**: entregue pelo membro, ela e cumprida (o premio da "
				  + "Patrulha por cima da recompensa)", missaoDeProcurado && PresoNaPatrulha(foragidoJogador) && Ouviu("MISSÃO CUMPRIDA")
					 && pl.Karma >= karma + PatrulhaGalactica.KarmaDaMissao
					 && pl.Ficha.Zeni >= zeni + PatrulhaGalactica.ZeniDaMissao + PatrulhaGalactica.Recompensa(1),
				  $"missao={missaoDeProcurado} preso={PresoNaPatrulha(foragidoJogador)} zeni {zeni:N0} -> {pl.Ficha.Zeni:N0}; {Ultimos()}");

			// ============================ K6. o membro procurado e expulso
			for (int i = 0; i < (int)PatrulhaGalactica.Limiares[0]; i++) CrimeContraOPovo(pl, pl.Zone.Name, false);
			EscutaDeAvisos.Clear();
			TickDaPatrulha();
			Checa("(o pedido 198i) K6. **O MEMBRO QUE VIRA PROCURADO E EXPULSO** no segundo seguinte", !MembroDaPatrulha(pl) && Ouviu("EXPULSO"),
				  Ultimos());
			if (FichaOuNulo(pl) is { } suja) ZerarOsCrimes(suja);
			_cacadas.Remove(pl.Id);

			// ============================ K7. sair
			Verbo(pl, VerboEntrar, "");
			bool voltou = MembroDaPatrulha(pl);
			Verbo(pl, VerboSair, "");
			Checa("(o pedido 198i) K7. **SAIR DEIXA O CARGO** (e a missao)", voltou && !MembroDaPatrulha(pl) && FichaOuNulo(pl)?.Missao == null);

			Checa("(o pedido 198i) K8. **OS VERBOS DO CARGO CABEM NO FIO** (ate 24 letras)",
				  new[] { VerboEntrar, VerboSair, VerboMissao }.All(v => v.Length <= 24));

			// ============================ K9. (o pedido 200) o vilao pos-saga vira a missao da Patrulha
			// De volta ao cargo (o K7 saiu), com a missao de um foragido; o Freeza fica solto invadindo Icer -- e a missao vira a dele.
			Verbo(pl, VerboEntrar, "");
			bool atrasDoForagido = MembroDaPatrulha(pl) && FichaOuNulo(pl)?.Missao is { Tipo: MissaoForagido };
			ZoneKey icer = ZoneKey.Premade("Icer");
			EscutaDeAvisos.Clear();
			bool soltou = PalcoSV_Vencer(pl.Id, "freeza_namek", 2, icer.Name);
			VilaoSolto? solto = _soltos.Find(v => v.Elo == "freeza_namek");
			MissaoDaPatrulha? contra = FichaOuNulo(pl)?.Missao;
			var fioDoVilao = LerOFioDaMissao(EscutaDaMissao.LastOrDefault(x => x.Para == pl.Id).Fio);
			PlanetaNoEspaco? peloFioDoVilao = fioDoVilao.NaCarta && Sistemas.Do(SeedDoUniverso, fioDoVilao.Sx, fioDoVilao.Sy) is { } sv
											  && fioDoVilao.K < sv.Orbitas ? sv.Planeta(fioDoVilao.K) : null;
			Checa("(o pedido 200) K9. **O VILAO POS-SAGA QUE INVADE VIRA A MISSAO DE QUEM E DA PATRULHA**: o membro atras de um foragido passa a ir "
				  + "atras dele, no planeta que ele invade (o aviso e a missao dele), e o fio do botao do Nav leva esse planeta",
				  atrasDoForagido && soltou && solto != null && contra is { Tipo: MissaoVilao } && contra.Alvo == solto.Elo && contra.Zona.Equals(icer)
					 && Ouviu($"MISSÃO DA PATRULHA: {solto.Nome} invade") && peloFioDoVilao is { } pv && Espaco.ZonaDe(pv).Equals(icer),
				  $"foragido antes={atrasDoForagido}, solto={soltou} em {solto?.ZonaNome}; missao {contra?.Tipo} em {contra?.ZonaNome}; "
				  + $"fio -> {peloFioDoVilao?.Nome}; {Ultimos()}");

			// ============================ K9b. sem missao, a primeira que vem e a do vilao
			if (FichaOuNulo(pl) is { } semMissao) semMissao.Missao = null;
			Verbo(pl, VerboMissao, "");
			Checa("(o pedido 200) K9b. **SEM MISSAO, A QUE VEM PRIMEIRO E A DO VILAO POS-SAGA** (antes do foragido)",
				  solto != null && FichaOuNulo(pl)?.Missao is { Tipo: MissaoVilao } primeira && primeira.Alvo == solto.Elo,
				  $"veio a missao {FichaOuNulo(pl)?.Missao?.Tipo} em {FichaOuNulo(pl)?.Missao?.ZonaNome}");

			// ============================ K9c. (o pedido 206) passados os dois dias sem luta, ele some -- e a Patrulha perde o rastro
			SorteioDoPlanetaDeTeste = 0;
			EscutaDeAvisos.Clear();
			if (solto != null) AdiantoDoRelogioDeTeste += solto.SaiEm - NowMs() + 1000;
			TickDosSoltos();
			Checa("(o pedido 206) K9c. **PASSADOS OS DOIS DIAS SEM LUTA ELE SOME, E A PATRULHA PERDE O RASTRO** (o membro e avisado)",
				  solto is { Sumido: true } && Ouviu("perdeu o rastro"), $"sumido={solto?.Sumido}; {Ultimos()}");
			Checa("(o pedido 206) K9c2. **...E A MISSAO QUE VEM NAO E CONTRA O VILAO SUMIDO** (nao ha onde caca-lo)",
				  FichaOuNulo(pl)?.Missao is not { Tipo: MissaoVilao }, $"veio a missao {FichaOuNulo(pl)?.Missao?.Tipo} em {FichaOuNulo(pl)?.Missao?.ZonaNome}");

			// ============================ K9c3. dias depois ele ataca outro planeta, e a missao volta
			if (solto != null) AdiantoDoRelogioDeTeste += solto.VoltaEm - NowMs() + 1000;
			TickDosSoltos();
			Checa("(o pedido 206) K9c3. **DIAS DEPOIS ELE ATACA OUTRO PLANETA, E A MISSAO DA PATRULHA VOLTA** (no planeta novo)",
				  solto is { Sumido: false } && !solto.Zona.Equals(icer) && FichaOuNulo(pl)?.Missao is { Tipo: MissaoVilao } seguiu && seguiu.Zona.Equals(solto.Zona),
				  $"vilao em {solto?.ZonaNome}, missao {FichaOuNulo(pl)?.Missao?.Tipo} em {FichaOuNulo(pl)?.Missao?.ZonaNome}");

			// ============================ K9d. derrotado pelo membro, a missao paga o zeni do vilao
			ServerPlayer? corpoDoSolto = null;
			if (solto != null)
			{
				MoveToZone(pl.Id, solto.Zona, PontoDeNascimento(solto.Zona) + new Vec2(30 * T, 18 * T));
				TickDosSoltos();   // com gente no planeta, o corpo nasce
				corpoDoSolto = _players.GetValueOrDefault(solto.Corpo);
			}
			zeni = pl.Ficha.Zeni;
			EscutaDeAvisos.Clear();
			if (corpoDoSolto != null)
			{
				corpoDoSolto.Ficha.KO = true;
				AoPerderALuta(corpoDoSolto, pl, morreu: false);
			}
			string pago = PatrulhaGalactica.ZeniDaMissaoDeVilao.ToString("N0", Pt);
			int linhasDaDerrota = solto == null ? -1
				: NoticiasDoDiaDeTeste.Count(n => n.Tipo == TipoDeNoticia.VilaoDerrotado && n.Texto.Contains($"derrotou {solto.Nome}", StringComparison.Ordinal));
			bool comOCargo = solto != null && NoticiasDoDiaDeTeste.Any(n => n.Texto.Contains($"da Patrulha Galáctica, derrotou {solto.Nome}", StringComparison.Ordinal));
			Checa("(o pedido 200) K9d. **DERROTADO PELO MEMBRO, O VILAO POS-SAGA PAGA A MISSAO DELE** (o zeni da missao do vilao, e a missao acaba)",
				  corpoDoSolto != null && solto != null && !_soltos.Contains(solto) && Ouviu("MISSÃO CUMPRIDA") && Ouviu($"te paga {pago} zeni")
					 && pl.Ficha.Zeni >= zeni + PatrulhaGalactica.ZeniDaMissaoDeVilao && FichaOuNulo(pl)?.Missao is not { Tipo: MissaoVilao },
				  $"corpo #{corpoDoSolto?.Id}, zeni {zeni:N0} -> {pl.Ficha.Zeni:N0}; {Ultimos()}");
			Checa("(o pedido 200) K9e. **O JORNAL DO DIA CONTA A DERROTA UMA VEZ SO, COM O CARGO** (a linha da Patrulha toma o lugar da do vilao derrotado)",
				  corpoDoSolto != null && linhasDaDerrota == 1 && comOCargo,
				  $"{linhasDaDerrota} linha(s) da derrota no jornal, com o cargo={comOCargo}");

			// ============================ K10. (2026-12-05, o pedido 290) a Patrulha na aba Cargos
			FamiliaDaPatrulhaNaAba(pl, Checa, forjados);
		}
		catch (Exception e)
		{
			Checa("a bancada correu ate o fim sem excecao", false, $"{e.GetType().Name}: {e.Message}\n{e.StackTrace}");
		}
		finally
		{
			foreach (int alvo in _cacadas.Keys.ToList()) EncerrarACacada(alvo);
			foreach (ServerPlayer o in forjados) RemoverNpc(o);
			ZerarOsSoltos();   // (o K9) o Freeza solto, o corpo e a tropa
			SalvarOsSoltos();
			SorteioDoPlanetaDeTeste = null;
			if (FichaOuNulo(pl) is { } fim) { ZerarOsCrimes(fim); fim.PresoAte = 0; fim.Membro = false; fim.Missao = null; }
			pl.Ficha.BP = bpAntes;
			pl.Ficha.Zeni = zeniAntes;
			pl.Karma = karmaAntes;
			MoveToZone(pl.Id, terra, PontoDeNascimento(terra));
			AdiantoDoRelogioDeTeste = adiantoAntes;
			PatrulhaVeCorpoSemTelaDeTeste = false;
			SorteioDaMissaoDeTeste = null;
			EscutaDeAvisos = null;
			EscutaDaMissao = null;
		}
		GD.Print($"===== BANCADA DO CARGO DA PATRULHA: {ok} OK, {falhou} FALHA =====\n");
	}

	// =====================================================================
	// K10 -- A PATRULHA NA ABA CARGOS (2026-12-05, o pedido 290)
	// =====================================================================
	/// <summary>A conta do "outro jogador" da K10 e o comeco da assinatura das fichas forjadas da lista grande (apagadas no fim, e no comeco).</summary>
	private const string ContaDoOutroK10 = "bancada_pg_outro", PrefixoDaListaK10 = "bancada_pg_lista_";

	/// <summary>O nome do outro jogador da K10, e quantas fichas forjadas a lista grande leva (mais que `PatrulhaGalactica.MembrosNaAba`).</summary>
	private const string NomeDoOutroK10 = "Jaco_da_bancada";
	private const int FichasDaListaK10 = 40;

	/// <summary>Um `S2C.Cargos` desmontado: quantos tronos, se a Patrulha apareceu ENTRE eles, o rabo (pelo leitor do cliente) e o que sobrou.</summary>
	private readonly record struct CargosDesmontados(bool Veio, int Tronos, bool PatrulhaEntreOsTronos, Jandirus.Client.GameClient.PatrulhaNaAbaVista Rabo,
													  int Sobra, int Bytes);

	/// <summary>
	/// DESMONTA O `S2C.Cargos` como o cliente: os tronos com os limites do `GameClient` (os mesmos do `LinhaDe` da `--seloteste`), e o rabo
	/// pelo PROPRIO leitor do cliente (`GameClient.LerAPatrulhaDaAba`) -- uma bancada com leitor dela daria verde num campo que chega vazio.
	/// </summary>
	private static CargosDesmontados DesmontarOsCargos(byte[]? fio)
	{
		if (fio == null || fio.Length == 0) return default;
		var r = new NetDataReader(fio);
		if ((Protocol.S2C)r.GetByte() != Protocol.S2C.Cargos) return default;
		int n = r.GetByte();
		bool entre = false;
		for (int i = 0; i < n; i++)
		{
			string chave = r.GetString(32);
			r.GetString(200);
			r.GetString(160);
			r.GetString(200);
			r.GetString(400);
			r.GetByte();
			r.GetByte();
			if (chave.Contains("patrulha", StringComparison.OrdinalIgnoreCase)) entre = true;
		}
		Jandirus.Client.GameClient.PatrulhaNaAbaVista rabo = Jandirus.Client.GameClient.LerAPatrulhaDaAba(r);
		return new CargosDesmontados(true, n, entre, rabo, r.AvailableBytes, fio.Length);
	}

	/// <summary>O ULTIMO `S2C.Cargos` que saiu pra este corpo desde que a escuta foi limpa (Veio = falso: nenhum saiu).</summary>
	private static CargosDesmontados UltimoPacoteDeCargos(List<(int Para, NetDataWriter Pacote)> ouvido, int para)
	{
		for (int i = ouvido.Count - 1; i >= 0; i--)
			if (ouvido[i].Para == para) return DesmontarOsCargos(ouvido[i].Pacote.CopyData());
		return default;
	}

	private static string Rabo(CargosDesmontados d) => !d.Veio ? "nenhum S2C.Cargos saiu"
		: !d.Rabo.Veio ? $"{d.Tronos} tronos e SEM o rabo da Patrulha"
		: $"membro={d.Rabo.Membro}, falta='{d.Rabo.Falta}', {d.Rabo.Nomes?.Length ?? 0} nome(s) de {d.Rabo.Total}: "
		  + string.Join(", ", (d.Rabo.Nomes ?? []).Take(3).Select(x => x.Length > 24 ? x[..24] + "..." : x));

	/// <summary>A familia K10 (dentro do `try` da bancada, depois da K9e). O host sai daqui membro; o `finally` da bancada o tira.</summary>
	private void FamiliaDaPatrulhaNaAba(ServerPlayer pl, Action<string, bool, string> checa, List<ServerPlayer> forjados)
	{
		const int T = ZoneCollision.TileSize;
		string eu = pl.Name;
		string sigOutro = ServerPlayer.AssinaturaDe(ContaDoOutroK10, 0);
		var ouvido = new List<(int Para, NetDataWriter Pacote)>();
		List<(int Para, NetDataWriter Pacote)>? escutaAntes = EscutaDeCargos;
		EscutaDeCargos = ouvido;
		void LimparAsForjadas()
		{
			foreach (string k in _patrulha.Keys.Where(k => k.StartsWith(PrefixoDaListaK10, StringComparison.Ordinal) || k == sigOutro).ToList())
				_patrulha.Remove(k);
		}
		try
		{
			// a sobra de uma rodada cortada no meio (o `patrulha.json` da pasta da bancada fica de uma rodada pra outra)
			LimparAsForjadas();
			pl.Ficha.BP = PatrulhaGalactica.BpParaEntrar + 1000;
			pl.Karma = Math.Max(pl.Karma, 10);
			if (FichaOuNulo(pl) is { } limpa) { ZerarOsCrimes(limpa); limpa.PresoAte = 0; }
			_cacadas.Remove(pl.Id);
			if (!MembroDaPatrulha(pl)) Verbo(pl, VerboEntrar, "");
			bool eraMembro = MembroDaPatrulha(pl);

			// ---- K10a. quem sai some da lista
			ouvido.Clear();
			Verbo(pl, VerboSair, "");
			CargosDesmontados saiu = UltimoPacoteDeCargos(ouvido, pl.Id);
			checa("(o pedido 290) K10a. **QUEM SAI DA PATRULHA SOME DA LISTA DA ABA**: sair empurra o `S2C.Cargos` novo (sem ninguem pedir), com "
				  + "membro=nao e sem o nome dele", eraMembro && !MembroDaPatrulha(pl) && saiu.Rabo.Veio && !saiu.Rabo.Membro && !saiu.Rabo.Nomes.Contains(eu),
				  $"era membro={eraMembro}; {Rabo(saiu)}");

			// ---- K10b. quem nao pode entrar recebe o porque (o texto do servidor)
			pl.Ficha.BP = PatrulhaGalactica.BpParaEntrar - 1;
			string porque = PorQueNaoEntra(pl);
			bool ReguaDoPorque(CargosDesmontados d) =>
				d.Rabo.Veio && !d.Rabo.Membro && porque.Contains("só aceita quem tem", StringComparison.Ordinal) && d.Rabo.Falta == porque
				&& !d.Rabo.Nomes.Contains(eu);
			ouvido.Clear();
			Verbo(pl, "cargos", "");   // o pedido de producao da lista (a aba vazia, o verbo Ranks)
			CargosDesmontados fraco = UltimoPacoteDeCargos(ouvido, pl.Id);
			checa("(o pedido 290) K10b. **QUEM NAO PODE ENTRAR RECEBE O PORQUE** no cartao: a falta do pacote e a frase do `PorQueNaoEntra` (o BP abaixo de 50 mil)",
				  ReguaDoPorque(fraco), Rabo(fraco));
			PatrulhaForaDoPacoteDeTeste = true;
			try
			{
				ouvido.Clear();
				Verbo(pl, "cargos", "");
				CargosDesmontados semRabo = UltimoPacoteDeCargos(ouvido, pl.Id);
				checa("(o pedido 290) K10b (defeito injetado: o `S2C.Cargos` sem o rabo da Patrulha, o de antes) a mesma regua REPROVA",
					  !ReguaDoPorque(semRabo), Rabo(semRabo));
			}
			finally { PatrulhaForaDoPacoteDeTeste = false; }

			// ---- K10c. os tronos byte a byte, e a Patrulha depois deles
			PatrulhaForaDoPacoteDeTeste = true;
			byte[] velho;
			try
			{
				ouvido.Clear();
				MandarCargos(pl);
				velho = ouvido.Count > 0 ? ouvido[^1].Pacote.CopyData() : [];
			}
			finally { PatrulhaForaDoPacoteDeTeste = false; }
			ouvido.Clear();
			MandarCargos(pl);
			byte[] novo = ouvido.Count > 0 ? ouvido[^1].Pacote.CopyData() : [];
			CargosDesmontados d = DesmontarOsCargos(novo);
			checa("(o pedido 290) K10c. **OS TRONOS DO PACOTE FICAM BYTE A BYTE COMO ANTES**, e a Patrulha vem no FIM (ela nao e um trono: nenhuma chave de "
				  + "trono e dela), lida inteira pelo cliente", velho.Length > 0 && novo.Length > velho.Length && novo.AsSpan(0, velho.Length).SequenceEqual(velho)
					 && d.Tronos == Jandirus.Core.Ranks.Cargos.Todos.Length && !d.PatrulhaEntreOsTronos && d.Rabo.Veio && d.Sobra == 0,
				  $"{velho.Length} -> {novo.Length} bytes; {d.Tronos} tronos de {Jandirus.Core.Ranks.Cargos.Todos.Length}; sobra {d.Sobra}");

			// ---- K10d. entrar pelo verbo do botao: o nome na lista, sem Espirito
			pl.Ficha.BP = PatrulhaGalactica.BpParaEntrar + 1000;
			int provasAntes = _provasDoCargo.Count, corposAntes = _players.Count;
			ouvido.Clear();
			Verbo(pl, VerboEntrar, "");
			CargosDesmontados entrou = UltimoPacoteDeCargos(ouvido, pl.Id);
			checa("(o pedido 290) K10d. **ENTRAR (O VERBO DO BOTAO) POE O NOME NA LISTA, SEM ESPIRITO**: o pacote chega sozinho com membro=sim, falta "
				  + "vazia e o nome dele; nenhuma prova de Espirito comeca e nenhum corpo nasce",
				  MembroDaPatrulha(pl) && entrou.Rabo.Veio && entrou.Rabo.Membro && entrou.Rabo.Falta.Length == 0 && entrou.Rabo.Nomes.Contains(eu)
					 && _provasDoCargo.Count == provasAntes && _players.Count == corposAntes,
				  $"provas {provasAntes} -> {_provasDoCargo.Count}, corpos {corposAntes} -> {_players.Count}; {Rabo(entrou)}");

			// ---- K10e/K10f. outro jogador entra e sai: a aba de quem esta no jogo acompanha
			var outro = new ServerPlayer
			{
				Id = _nextId++, Peer = null, Name = NomeDoOutroK10, Race = "Human", Genero = "Male", Idade = 25, Zone = pl.Zone,
				Pos = pl.Pos + new Vec2(3 * T, 0), Conta = ContaDoOutroK10, Slot = 0,
				Ficha = new Jandirus.Core.Stats.Fighter { Race = "Human", BP = PatrulhaGalactica.BpParaEntrar + 1000 }, Livro = new Jandirus.Core.Skills.SkillBook(),
			};
			outro.Ficha.Class = "Normal";
			outro.Karma = 10;
			PorNoMundo(outro);
			forjados.Add(outro);
			bool ReguaDoOutro(CargosDesmontados x) => MembroDaPatrulha(outro) && x.Rabo.Veio && x.Rabo.Nomes.Contains(NomeDoOutroK10);
			ouvido.Clear();
			Verbo(outro, VerboEntrar, "");
			CargosDesmontados viu = UltimoPacoteDeCargos(ouvido, pl.Id);
			checa("(o pedido 290) K10e. **OUTRO JOGADOR ENTRA E A ABA DE QUEM ESTA NO JOGO RECEBE O NOME DELE** (a lista viva, como a troca de trono)",
				  ReguaDoOutro(viu), Rabo(viu));
			ouvido.Clear();
			Verbo(outro, VerboSair, "");
			CargosDesmontados sumiu = UltimoPacoteDeCargos(ouvido, pl.Id);
			checa("(o pedido 290) K10f. **...E QUANDO ELE SAI, O NOME SOME DA ABA DE QUEM ESTA NO JOGO**",
				  !MembroDaPatrulha(outro) && sumiu.Rabo.Veio && !sumiu.Rabo.Nomes.Contains(NomeDoOutroK10) && sumiu.Rabo.Nomes.Contains(eu), Rabo(sumiu));
			PatrulhaNaoAvisaAAbaDeTeste = true;
			try
			{
				ouvido.Clear();
				Verbo(outro, VerboEntrar, "");
				CargosDesmontados calado = UltimoPacoteDeCargos(ouvido, pl.Id);
				checa("(o pedido 290) K10e (defeito injetado: entrar nao empurra a lista pras abas) a mesma regua REPROVA", !ReguaDoOutro(calado), Rabo(calado));
			}
			finally { PatrulhaNaoAvisaAAbaDeTeste = false; }
			Verbo(outro, VerboSair, "");

			// ---- K10i/K10h. (2026-12-06, a revisao) o personagem APAGADO (a vaga reciclada chama o `EsquecerNaPatrulha`): a ficha de quem nao
			// era membro some calada; a do membro some e a aba de quem esta no jogo recebe a lista sem ele
			bool tinhaFicha = _patrulha.ContainsKey(sigOutro) && !MembroDaPatrulha(outro);
			ouvido.Clear();
			EsquecerNaPatrulha(sigOutro);
			checa("(o pedido 290) K10i. **APAGAR QUEM NAO ERA MEMBRO NAO EMPURRA NADA**: a ficha dele some do `patrulha.json` e nenhum `S2C.Cargos` sai",
				  tinhaFicha && !_patrulha.ContainsKey(sigOutro) && ouvido.Count == 0,
				  $"tinha ficha sem ser membro={tinhaFicha}; ficha depois={_patrulha.ContainsKey(sigOutro)}; pacotes {ouvido.Count}");
			bool ReguaDoApagado(CargosDesmontados x) =>
				!_patrulha.ContainsKey(sigOutro) && x.Rabo.Veio && !x.Rabo.Nomes.Contains(NomeDoOutroK10) && x.Rabo.Nomes.Contains(eu);
			Verbo(outro, VerboEntrar, "");
			bool entrouDeNovo = MembroDaPatrulha(outro);
			ouvido.Clear();
			EsquecerNaPatrulha(sigOutro);
			CargosDesmontados apagado = UltimoPacoteDeCargos(ouvido, pl.Id);
			checa("(o pedido 290) K10h. **O MEMBRO APAGADO SOME DA ABA DE QUEM ESTA NO JOGO**: apagar o personagem empurra o `S2C.Cargos` sem o nome dele",
				  entrouDeNovo && ReguaDoApagado(apagado), $"era membro={entrouDeNovo}; {Rabo(apagado)}");
			Verbo(outro, VerboEntrar, "");
			PatrulhaNaoAvisaAAbaDeTeste = true;
			try
			{
				ouvido.Clear();
				EsquecerNaPatrulha(sigOutro);
				CargosDesmontados calado = UltimoPacoteDeCargos(ouvido, pl.Id);
				checa("(o pedido 290) K10h (defeito injetado: apagar o membro nao empurra a lista pras abas) a mesma regua REPROVA",
					  !ReguaDoApagado(calado), Rabo(calado));
			}
			finally { PatrulhaNaoAvisaAAbaDeTeste = false; }

			// ---- K10j. (2026-12-06, a revisao) o corpo sem conexao (NPC, forjado) nao monta o pacote -- medido SEM a escuta, como em jogo
			EscutaDeCargos = null;
			try
			{
				int listas = ListasDaPatrulhaMontadasDeTeste;
				MandarCargos(outro);
				int semConexao = ListasDaPatrulhaMontadasDeTeste - listas;
				listas = ListasDaPatrulhaMontadasDeTeste;
				MandarCargos(pl);
				int comConexao = ListasDaPatrulhaMontadasDeTeste - listas;
				checa("(o pedido 290) K10j. **O CORPO SEM CONEXAO NAO MONTA O PACOTE DOS CARGOS** (nem a lista da Patrulha): nenhuma lista pro corpo forjado, "
					  + "uma pro jogador conectado", outro.Peer == null && pl.Peer != null && semConexao == 0 && comConexao == 1,
					  $"listas montadas: sem conexao {semConexao}, com conexao {comConexao}");
				CargosPraCorpoSemConexaoDeTeste = true;
				try
				{
					listas = ListasDaPatrulhaMontadasDeTeste;
					MandarCargos(outro);
					checa("(o pedido 290) K10j (defeito injetado: o pacote montado ate pro corpo sem conexao) a mesma regua REPROVA",
						  ListasDaPatrulhaMontadasDeTeste - listas != 0, $"listas montadas pro corpo sem conexao: {ListasDaPatrulhaMontadasDeTeste - listas}");
				}
				finally { CargosPraCorpoSemConexaoDeTeste = false; }
			}
			finally { EscutaDeCargos = ouvido; }

			// ---- K10g. a lista grande: cortada no teto, com o total, e nenhum nome vazio
			string sobra = new('x', Protocol.MaxNomeNoFio + 10);   // acima do teto do nome no fio: so chega inteiro se o servidor cortar
			for (int i = 0; i < FichasDaListaK10; i++)
				_patrulha[$"{PrefixoDaListaK10}{i:00}"] = new FichaDaPatrulha
					{ Assinatura = $"{PrefixoDaListaK10}{i:00}", Nome = $"{PrefixoDaListaK10}{i:00}_{sobra}", Membro = true };
			int membros = _patrulha.Values.Count(f => f.Membro && f.Nome.Length > 0);
			ouvido.Clear();
			MandarCargos(pl);
			CargosDesmontados grande = UltimoPacoteDeCargos(ouvido, pl.Id);
			string[] vieram = grande.Rabo.Nomes ?? [];
			checa($"(o pedido 290) K10g. **A LISTA GRANDE E CORTADA NO TETO ({PatrulhaGalactica.MembrosNaAba} nomes) COM O TOTAL**, e nenhum nome chega vazio "
				  + "(cada um cortado no teto do nome no fio)", grande.Rabo.Veio && vieram.Length == PatrulhaGalactica.MembrosNaAba && grande.Rabo.Total == membros
					 && vieram.All(x => x.Length is > 0 and <= Protocol.MaxNomeNoFio) && grande.Sobra == 0,
				  $"{vieram.Length} nome(s) de {grande.Rabo.Total} (gravados {membros}); vazios {vieram.Count(x => x.Length == 0)}; "
				  + $"{grande.Bytes} bytes; sobra {grande.Sobra}");
		}
		finally
		{
			LimparAsForjadas();
			SalvarAPatrulha();
			EscutaDeCargos = escutaAntes;
			PatrulhaForaDoPacoteDeTeste = false;
			PatrulhaNaoAvisaAAbaDeTeste = false;
			CargosPraCorpoSemConexaoDeTeste = false;
		}
	}

	private static (bool Membro, bool Tem, bool NaCarta, int Sx, int Sy, int K, ulong Semente) LerOFioDaMissao(byte[]? fio)
	{
		if (fio == null || fio.Length == 0) return default;
		var r = new NetDataReader(fio);
		if (r.GetByte() != (byte)Protocol.S2C.MissaoDaPatrulha) return default;
		bool membro = r.GetBool();
		if (!membro) return (false, false, false, 0, 0, -1, 0);
		bool tem = r.GetBool();
		if (!tem) return (true, false, false, 0, 0, -1, 0);
		r.GetString();
		bool naCarta = r.GetBool();
		if (!naCarta) return (true, true, false, 0, 0, -1, 0);
		return (true, true, true, r.GetInt(), r.GetInt(), r.GetByte(), r.GetULong());
	}
}
