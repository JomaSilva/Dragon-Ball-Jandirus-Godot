using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// A BANCADA DO AVISO DE MEMBRO ARRANCADO (`--avisomembroteste`) -- o pedido 280 do dono (2026-12-01):
///
///   *"...so notifique caso seja um player sendo desmembrado, ou um boss, ou se for um npc q ta no target desse jogador, e somente o
///   jogador q ta com target no npc q vai receber notificacao se ele for desmembrado"*.
///
/// No PRIMEIRO LOGIN, hospedando: "e um jogador" (`EhJogador`) pede um corpo com `Peer`, e o host e o jogador de verdade que perde um
/// braco aqui; tres corpos de bancada pegam o `Peer` dele EMPRESTADO, um de cada vez (o B que assiste na M1, o A que mira na M2 e a
/// vitima da M6b), e o devolvem logo depois (num `finally`, e de novo no `Tirar`), como na `--batismoteste`. O que o pedido corta e a
/// linha na TELA de quem joga: por isso quem ASSISTE tambem e jogador nas duas primeiras reguas.
/// Todo membro cai pelo funil de producao (`CombatState.Arrancar`, o `LopLimb`), e quem fala e o `AnunciarMembroPerdido`
/// (`GameServer.Membros.cs`), pelo gancho `AoDecepar`. As reguas CONTAM quantas vezes a frase de quem assiste saiu na escuta dos avisos
/// (uma entrada por destinatario) e conferem PRA QUEM ela saiu na escuta das entregas.
///
/// O PALCO: um ponto da Terra sem corpo nenhum a vista, tres corpos forjados a 3 tiles dele (AvisoA, AvisoB, AvisoC) e a vitima de
/// cada regua no ponto, tirada do mundo quando a regua acaba. Antes de cada perda a regua confere quem esta a vista da vitima: um
/// corpo do mundo que tenha chegado perto reprova a regua com o nome dele, e nao vira um numero errado sem explicacao.
///
///   (M1) NPC comum sem ninguem mirando: ninguem le, nem o B, que assiste como JOGADOR (o Peer do host emprestado), sem mirar.
///   (M2) so quem o MIRA le (o A, JOGADOR pelo Peer emprestado, mira o NPC; o B mira o A; o C nada): 1.   (M3) dois mirando: 2.
///   (M4) quem mira de LONGE (23 tiles) nao le; (M4b) a 21 tiles le; (M4c) na FRONTEIRA, a 22 tiles exatos (o `RaioDaVista`), le.
///   (M5) o CHEFE avisa a todos a vista: 3.                 (M6) o JOGADOR avisa a todos: o host, e (M6b) o corpo com o Peer dele.
///   (M8) o corpo forjado sem dono segue a regra do NPC: 0, e (M8b) 1 com mira.
///   (M9) a frase de QUEM PERDEU saiu uma vez em cada uma das onze perdas.
///   Nao ha regua M7: o corpo largado de um jogador nao chega ao `AnunciarMembroPerdido` como ele mesmo (ver o comentario la).
///
///     Godot --headless --path . --host --rede 13131 --avisomembroteste --raca Human --conta bancada_avisomembro_cn --nome Plateia
/// </summary>
public partial class GameServer
{
	private bool? _avisoDeMembroDeTeste;

	/// <summary>O que uma perda fez sair: se o membro caiu, quem estava a vista, a frase de quem assiste (quantas vezes e pra quem), a do proprio.</summary>
	private readonly record struct PerdaOuvida(bool Caiu, string AVista, int Alheia, string Para, int Propria, string Ouvido);

	/// <summary>A unica linha desta bancada no `Entrar`: a flag e lida aqui, e ela roda uma vez so.</summary>
	private void RodarBancadaDoAvisoDeMembroSePedida(ServerPlayer pl)
	{
		_avisoDeMembroDeTeste ??= Array.IndexOf(OS.GetCmdlineArgs(), "--avisomembroteste") >= 0;
		if (_avisoDeMembroDeTeste != true) return;
		_avisoDeMembroDeTeste = false;
		RodarBancadaDoAvisoDeMembro(pl);
	}

	private void RodarBancadaDoAvisoDeMembro(ServerPlayer pl)
	{
		GD.Print("\n[avisomembro] ================ O AVISO DE MEMBRO ARRANCADO (dono, 2026-12-01, o pedido 280) ================");
		int ok = 0, falhou = 0;
		void Checa(string nome, bool cond, string detalhe = "")
		{
			if (cond) { ok++; GD.Print($"[avisomembro]   OK    {nome}   [{detalhe}]"); }
			else { falhou++; GD.PrintErr($"[avisomembro]   FALHA {nome}   [{detalhe}]"); }
		}

		const float T = ZoneCollision.TileSize;
		ZoneKey terra = ZonaDaBancadaDeProjetil;

		// ============================ O MUNDO VOLTA COMO ESTAVA ============================
		ZoneKey zonaDeAntes = pl.Zone;
		Vec2 posDeAntes = pl.Pos;
		int alvoDeAntes = pl.AlvoId;
		double kiDeAntes = pl.Ficha.Ki;
		List<(bool Decepado, double Vida)> corpoDeAntes = [.. pl.Combate.Corpo.Partes.Select(m => (m.Decepado, m.Vida))];
		List<string>? avisosDeAntes = EscutaDeAvisos;
		List<(int Para, string Autor, string Texto)>? entregasDeAntes = EscutaDeEntregas;
		List<PecaNoChao> pecasDeAntes = [.. PecasDaZona(terra.Hash)];
		int? pecasContadasDeAntes = _pecasContadas.TryGetValue(terra.Hash, out int contadas) ? contadas : null;
		List<ServerPlayer> criados = [];
		List<string> proprias = [];

		void DevolverOHost()
		{
			List<BodyPart> partes = pl.Combate.Corpo.Partes;
			for (int i = 0; i < partes.Count && i < corpoDeAntes.Count; i++)
			{
				partes[i].Decepado = corpoDeAntes[i].Decepado;
				partes[i].Vida = corpoDeAntes[i].Vida;
			}
			pl.Combate.SincronizarVida();
			pl.Ficha.Ki = kiDeAntes;
			pl.Zone = zonaDeAntes;
			pl.Pos = posDeAntes;
			pl.AlvoId = alvoDeAntes;
		}
		ServerPlayer Corpo(string nome, Vec2 onde)
		{
			ServerPlayer f = Forjar(nome, onde, 5_000);
			criados.Add(f);
			return f;
		}
		ServerPlayer? Npc(string molde, ulong lugar, Vec2 onde)
		{
			ServerPlayer? n = NascerNpc(molde, terra, onde, lugar);
			if (n != null) criados.Add(n);
			return n;
		}
		// O `Peer` EMPRESTADO sai antes: o `RemoverNpc` recusa corpo com dono na tela.
		void Tirar(ServerPlayer? v)
		{
			if (v == null) return;
			v.Peer = null;
			RemoverNpc(v);
			criados.Remove(v);
		}
		void Soltar()
		{
			foreach (ServerPlayer o in criados) Mirar(o, 0);
		}
		string Nome(int id) => _players.TryGetValue(id, out ServerPlayer? q) ? q.Name : $"#{id}";
		string AVista(ServerPlayer v) => string.Join(",", ZoneList(v.Zone.Hash)
			.Where(o => o != v && (o.Pos - v.Pos).LengthSquared <= RaioDaVista * RaioDaVista)
			.Select(o => o.Name).Order(StringComparer.Ordinal));

		// AS FRASES ESPERADAS, escritas a mao: a de quem assiste e o comeco da de quem perdeu.
		static (string Alheia, string Propria) Frases(string dono, string membro) => membro switch
		{
			"Braco direito" => ($"o braço direito de {dono} foi ARRANCADO!", "seu braço direito foi ARRANCADO!"),
			"Braco esquerdo" => ($"o braço esquerdo de {dono} foi ARRANCADO!", "seu braço esquerdo foi ARRANCADO!"),
			"Perna esquerda" => ($"a perna esquerda de {dono} foi ARRANCADA!", "sua perna esquerda foi ARRANCADA!"),
			"Perna direita" => ($"a perna direita de {dono} foi ARRANCADA!", "sua perna direita foi ARRANCADA!"),
			_ => throw new ArgumentException($"membro sem frase escrita na bancada: {membro}"),
		};

		PerdaOuvida Perder(ServerPlayer v, string membro)
		{
			(string alheia, string propria) = Frases(v.Name, membro);
			string aVista = AVista(v);
			EscutaDeAvisos = [];
			EscutaDeEntregas = [];
			BodyPart? m = v.Combate.Corpo.Achar(membro);
			bool inteiro = m is { Decepado: false };
			if (m != null) v.Combate.Arrancar(m);
			List<string> ouvido = [.. EscutaDeAvisos];
			string para = string.Join(",", EscutaDeEntregas.Where(e => e.Texto == alheia).Select(e => Nome(e.Para)).Order(StringComparer.Ordinal));
			var r = new PerdaOuvida(inteiro && m is { Decepado: true }, aVista, ouvido.Count(t => t == alheia), para,
									ouvido.Count(t => t.StartsWith(propria, StringComparison.Ordinal)), string.Join(" | ", ouvido));
			proprias.Add($"{v.Name}/{membro}: {r.Propria}x");
			return r;
		}

		// UMA REGUA: a vitima perde o membro, e a frase de quem assiste tem de sair EXATAMENTE `esperado` vezes, pra exatamente `para`.
		// A montagem (a vitima existe, o membro estava no lugar e caiu, a vista estao so os corpos da regua, e o que cada regua pede
		// em `montou`) entra na mesma conta: regua que nao montou reprova com o porque.
		void Regua(string nome, ServerPlayer? v, string membro, string aVista, int esperado, string para, bool montou = true, string comoMontou = "")
		{
			if (v == null) { Checa(nome, false, $"(montagem) a vitima nao existe: {comoMontou}"); return; }
			PerdaOuvida r = Perder(v, membro);
			Checa(nome, montou && r.Caiu && r.AVista == aVista && r.Alheia == esperado && r.Para == para,
				  $"montou {montou} ({comoMontou}); {membro} caiu {r.Caiu}; a vista [{r.AVista}] (esperado [{aVista}]); a frase de quem assiste "
				  + $"saiu {r.Alheia}x (esperado {esperado}x) pra [{r.Para}] (esperado [{para}]); ouvido: {r.Ouvido}");
		}

		const string Tres = "AvisoA,AvisoB,AvisoC";

		try
		{
			// =====================================================================
			// (M0) O PALCO
			// =====================================================================
			_pjMapa ??= MapaDaZonaOuCatalogo(terra);
			_pjProximoCorredor = 8;
			Vec2 p = default;
			string estranhos = "";
			float folga = RaioDaVista + 2 * T;
			for (int tentativa = 0; tentativa < 40; tentativa++)
			{
				p = CorredorSeco(4);
				Vec2 aqui = p;
				estranhos = string.Join(",", ZoneList(terra.Hash)
					.Where(o => (o.Pos - aqui).LengthSquared <= folga * folga).Select(o => $"{o.Name}#{o.Id}"));
				if (estranhos.Length == 0) break;
				_pjProximoCorredor += 12;
			}
			ServerPlayer a = Corpo("AvisoA", p + new Vec2(3 * T, 0));
			ServerPlayer b = Corpo("AvisoB", p + new Vec2(0, 3 * T));
			ServerPlayer c = Corpo("AvisoC", p + new Vec2(-3 * T, 0));
			// OS DE LONGE (a 21, 22 e 23 tiles) vao pro lado do ponto em que cabem no mapa: o corredor acha o ponto perto da borda de cima e
			// da esquerda, entao o lado preferido e o de baixo (Y) e o da direita (X). A montagem cobra que caibam.
			float larguraDoMapa = (_pjMapa?.Width ?? 0) * T, alturaDoMapa = (_pjMapa?.Height ?? 0) * T;
			float ladoX = p.X + 23 * T < larguraDoMapa ? 1 : -1, ladoY = p.Y + 21 * T < alturaDoMapa ? 1 : -1;
			Vec2 ondeLonge = p + new Vec2(ladoX * 23 * T, 0), ondeFronteira = p + new Vec2(ladoX * RaioDaVista, 0);
			Vec2 ondeBeira = p + new Vec2(0, ladoY * 21 * T);
			bool Cabe(Vec2 q) => q.X >= 0 && q.Y >= 0 && q.X < larguraDoMapa && q.Y < alturaDoMapa;
			bool cabem = Cabe(ondeLonge) && Cabe(ondeFronteira) && Cabe(ondeBeira);
			Checa("(M0) o palco: um ponto da Terra sem corpo do mundo a vista, os tres corpos da bancada, e o host e JOGADOR; e os de longe "
				  + "(23, 22 e 21 tiles) cabem no mapa",
				  estranhos.Length == 0 && EhJogador(pl) && !EhJogador(a) && !EhJogador(b) && !EhJogador(c) && cabem,
				  $"ponto ({p.X:0},{p.Y:0}); corpos do mundo perto: [{estranhos}]; host jogador {EhJogador(pl)}; mapa {larguraDoMapa:0}x{alturaDoMapa:0}, "
				  + $"longe ({ondeLonge.X:0},{ondeLonge.Y:0}), fronteira ({ondeFronteira.X:0},{ondeFronteira.Y:0}), beira ({ondeBeira.X:0},{ondeBeira.Y:0})");

			// =====================================================================
			// (M1)-(M3) O NPC COMUM: SO QUEM O MIRA LE
			// =====================================================================
			GD.Print("[avisomembro] -- o NPC comum (um `cidadao` nascido pelo `NascerNpc`): so quem o tem no alvo le --");
			ServerPlayer? npc = Npc("cidadao", 280_001, p);
			bool comum = npc is { Papel.EhChefe: false } && !EhJogador(npc) && npc.DonoDoCorpoLargado == 0;
			string doNpc = $"molde {npc?.Papel?.Molde.Id ?? "-"}, chefe {npc?.Papel?.EhChefe}";
			// O B ASSISTE COMO JOGADOR: o `Peer` do host EMPRESTADO (o que o pedido corta e a linha na TELA de quem joga). Devolvido logo
			// depois, no `finally` (e de novo no `Tirar`), pra as reguas de baixo nao rodarem com o B jogador.
			b.Peer = pl.Peer;
			try
			{
				Regua("(M1) **NPC COMUM SEM NINGUEM MIRANDO: NINGUEM LE** que o braco dele caiu (tres a vista, nenhum com alvo) -- nem o B, que "
					  + "assiste como JOGADOR (o Peer do host emprestado) e nao mira",
					  npc, "Braco direito", Tres, 0, "", comum && EhJogador(b) && b.AlvoId == 0 && a.AlvoId == 0 && c.AlvoId == 0,
					  $"{doNpc}; B jogador {EhJogador(b)}; alvos A={a.AlvoId} B={b.AlvoId} C={c.AlvoId}");
			}
			finally { b.Peer = null; }

			Mirar(a, npc?.Id ?? 0);
			Mirar(b, a.Id);
			// Agora o JOGADOR e o A, que mira o NPC: ele le, e so ele. Devolvido logo depois, no `finally`.
			a.Peer = pl.Peer;
			try
			{
				Regua("(M2) **SO QUEM MIRA O NPC LE**: A mira o NPC, B mira o A (outro corpo), C nao mira ninguem -- so o A le, uma vez "
					  + "(o A e JOGADOR aqui, com o Peer do host emprestado; o B e o C nao)",
					  npc, "Braco esquerdo", Tres, 1, "AvisoA",
					  comum && EhJogador(a) && !EhJogador(b) && !EhJogador(c) && a.AlvoId == npc?.Id && b.AlvoId == a.Id && c.AlvoId == 0,
					  $"{doNpc}; A jogador {EhJogador(a)}; alvos A={a.AlvoId} B={b.AlvoId} C={c.AlvoId}");
			}
			finally { a.Peer = null; }

			Soltar();
			Mirar(a, npc?.Id ?? 0);
			Mirar(c, npc?.Id ?? 0);
			Regua("(M3) DOIS MIRANDO O NPC (A e C): os dois leem, cada um uma vez, e o B nao",
				  npc, "Perna esquerda", Tres, 2, "AvisoA,AvisoC", comum && a.AlvoId == npc?.Id && c.AlvoId == npc?.Id && b.AlvoId == 0,
				  $"{doNpc}; alvos A={a.AlvoId} B={b.AlvoId} C={c.AlvoId}");
			Soltar();
			Tirar(npc);

			// =====================================================================
			// (M4) QUEM MIRA DE LONGE NAO LE
			// =====================================================================
			GD.Print("[avisomembro] -- quem mira de longe: o raio da vista (22 tiles) continua valendo pra quem mira --");
			ServerPlayer? npc2 = Npc("cidadao", 280_002, p);
			bool comum2 = npc2 is { Papel.EhChefe: false } && !EhJogador(npc2);
			ServerPlayer longe = Corpo("AvisoLonge", ondeLonge);
			Mirar(a, npc2?.Id ?? 0);
			Mirar(longe, npc2?.Id ?? 0);
			bool longeForaDaVista = (longe.Pos - p).LengthSquared > RaioDaVista * RaioDaVista;
			Regua("(M4) **QUEM MIRA DE LONGE NAO LE**: o A (3 tiles) e um corpo a 23 tiles miram o NPC -- so o A le",
				  npc2, "Braco direito", Tres, 1, "AvisoA", comum2 && longeForaDaVista && a.AlvoId == npc2?.Id && longe.AlvoId == npc2?.Id,
				  $"o `Mirar` de longe deixou o alvo {longe.AlvoId} (o NPC e {npc2?.Id}); 23 tiles fora da vista {longeForaDaVista}");

			ServerPlayer beira = Corpo("AvisoBeira", ondeBeira);
			Mirar(beira, npc2?.Id ?? 0);
			Regua("(M4b) ...E A 21 TILES (dentro do raio) quem mira le: o A e o da beira, cada um uma vez; o de 23 tiles continua sem ler",
				  npc2, "Braco esquerdo", "AvisoA,AvisoB,AvisoBeira,AvisoC", 2, "AvisoA,AvisoBeira",
				  comum2 && beira.AlvoId == npc2?.Id && longe.AlvoId == npc2?.Id, $"alvos A={a.AlvoId} beira={beira.AlvoId} longe={longe.AlvoId}");

			// A FRONTEIRA: um corpo a EXATAMENTE `RaioDaVista` (22 tiles) do NPC, no eixo X -- a diferenca das posicoes e um inteiro exato
			// em float, e o quadrado dela e o mesmo numero que o `RaioDaVista * RaioDaVista` (a montagem confere). Prende o `<=`.
			Soltar();
			ServerPlayer fronteira = Corpo("AvisoFronteira", ondeFronteira);
			Mirar(fronteira, npc2?.Id ?? 0);
			float d2 = npc2 == null ? -1 : (fronteira.Pos - npc2.Pos).LengthSquared;
			Regua("(M4c) **NA FRONTEIRA DO RAIO QUEM MIRA LE**: um corpo a EXATAMENTE 22 tiles (o `RaioDaVista`) mira o NPC e le, uma vez; "
				  + "ninguem mais mira",
				  npc2, "Perna esquerda", "AvisoA,AvisoB,AvisoBeira,AvisoC,AvisoFronteira", 1, "AvisoFronteira",
				  comum2 && d2 == RaioDaVista * RaioDaVista && fronteira.AlvoId == npc2?.Id && a.AlvoId == 0 && beira.AlvoId == 0 && longe.AlvoId == 0,
				  $"distancia ao quadrado {d2:0.###} (o raio ao quadrado {RaioDaVista * RaioDaVista:0.###}); alvo da fronteira {fronteira.AlvoId}");
			Soltar();
			Tirar(npc2);
			Tirar(longe);
			Tirar(beira);
			Tirar(fronteira);

			// =====================================================================
			// (M5) O CHEFE AVISA A TODOS
			// =====================================================================
			GD.Print("[avisomembro] -- o chefe (o `freeza_namek`, molde com roteiro, nascido pelo `NascerNpc` sem saga nenhuma) --");
			ServerPlayer? chefe = Npc("freeza_namek", 280_003, p);
			Regua("(M5) **O CHEFE AVISA TODO MUNDO A VISTA**, sem ninguem mirando: os tres leem, cada um uma vez",
				  chefe, "Braco direito", Tres, 3, Tres, chefe is { Papel.EhChefe: true } && !EhJogador(chefe),
				  $"molde {chefe?.Papel?.Molde.Id ?? "-"}, chefe {chefe?.Papel?.EhChefe}");
			Tirar(chefe);

			// =====================================================================
			// (M6) O JOGADOR AVISA A TODOS
			// =====================================================================
			GD.Print("[avisomembro] -- o jogador: o host de verdade, e um corpo com o Peer dele emprestado --");
			// O host perde o braco no palco: ele vai pro ponto (na Terra) inteiro, e volta como estava logo depois.
			pl.Zone = terra;
			pl.Pos = p;
			pl.Combate.Corpo.Restaurar();
			try
			{
				Regua("(M6) **O MEMBRO DO JOGADOR AVISA TODO MUNDO A VISTA**: o host perde o braco direito, os tres leem, cada um uma vez",
					  pl, "Braco direito", Tres, 3, Tres, EhJogador(pl), $"host {pl.Name}, jogador {EhJogador(pl)}");
			}
			finally { DevolverOHost(); }

			ServerPlayer emprestado = Corpo("AvisoEmprestado", p);
			emprestado.Peer = pl.Peer;   // EMPRESTADO: sem `Peer` ele nao e jogador. Devolvido no `Tirar`, logo abaixo, e no `finally`.
			Regua("(M6b) ...E O CORPO COM O PEER DO JOGADOR (jogador pelo `EhJogador`) TAMBEM: os tres leem, cada um uma vez",
				  emprestado, "Braco direito", Tres, 3, Tres, EhJogador(emprestado), $"jogador {EhJogador(emprestado)}");
			Tirar(emprestado);

			// =====================================================================
			// (M8) O CORPO SEM DONO SEGUE A REGRA DO NPC
			// =====================================================================
			ServerPlayer semDono = Corpo("AvisoSemDono", p);
			bool semNada = semDono.Peer == null && semDono.Papel == null && semDono.DonoDoCorpoLargado == 0;
			Regua("(M8) O CORPO FORJADO SEM DONO (sem Peer, sem Papel: o clone e o cadaver do jogo) sem ninguem mirando: ninguem le",
				  semDono, "Braco direito", Tres, 0, "", semNada, $"sem peer, papel nem dono {semNada}");
			Mirar(a, semDono.Id);
			Regua("(M8b) ...e com o A mirando ele, so o A le, uma vez",
				  semDono, "Braco esquerdo", Tres, 1, "AvisoA", semNada && a.AlvoId == semDono.Id, $"alvo do A {a.AlvoId}");
			Soltar();
			Tirar(semDono);

			// =====================================================================
			// (M9) A FRASE DE QUEM PERDEU NAO MUDOU
			// =====================================================================
			// As onze perdas: tres do 1o NPC (M1-M3), tres do 2o (M4, M4b, M4c), o chefe (M5), o host (M6), o Peer emprestado (M6b) e duas
			// do corpo sem dono (M8, M8b).
			Checa("(M9) A FRASE DE QUEM PERDEU NAO MUDOU: em cada uma das onze perdas (NPC, chefe, host, Peer emprestado, sem dono) "
				  + "\"seu/sua ... foi ARRANCADO/A!\" saiu uma vez",
				  proprias.Count == 11 && proprias.TrueForAll(t => t.EndsWith(": 1x", StringComparison.Ordinal)), string.Join(" | ", proprias));
		}
		catch (Exception e)
		{
			falhou++;
			GD.PrintErr($"[avisomembro]   FALHA (MX) a bancada estourou no meio: {e}");
		}
		finally
		{
			foreach (ServerPlayer f in criados.ToList()) Tirar(f);
			DevolverOHost();
			EscutaDeAvisos = avisosDeAntes;
			EscutaDeEntregas = entregasDeAntes;
			List<PecaNoChao> pecas = PecasDaZona(terra.Hash);
			pecas.Clear();
			pecas.AddRange(pecasDeAntes);
			if (pecasContadasDeAntes is int n) _pecasContadas[terra.Hash] = n;
			else _pecasContadas.Remove(terra.Hash);

			GD.Print($"[avisomembro] ================ {ok} OK, {falhou} FALHA(S) ================\n");
		}
	}
}
