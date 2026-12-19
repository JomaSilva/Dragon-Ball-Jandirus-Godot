using Godot;
using Jandirus.Core.Ai;
using Jandirus.Core.Npc;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// A VIDA DIARIA DOS HABITANTES, NO SERVIDOR -- o atuador da <see cref="Rotina"/>, o dono do
/// <see cref="Habitat"/> de cada zona e o leitor do `rotina.json`.
///
/// ============================ O QUE MORA AQUI, E POR QUE SO ISTO ============================
/// A rotina (Core) decide; este arquivo executa pelos funis do jogador: a fala sai pelo `Falar`
/// (chat + balao, alcance de grito, limite de cadencia), o treino e a flag `train` da ficha (a
/// mesma da tecla do jogador, que da a pose de treino), o passo e o `PassoDaIa` (a mesma colisao
/// e velocidade do cerebro de combate). Conversa e convite sao pareados AQUI porque so o servidor
/// enxerga os dois corpos: a rotina de um pede "chame fulano", este arquivo chama a rotina do
/// outro e leva a resposta de volta, no mesmo tique.
///
/// ============================ O TREINO DO HABITANTE E COSMETICO -- decisao propria ============================
/// `TickFichas` chama `Treinar(pl)` pra TODO corpo com `train` ligado, e o `TrainGain` faria o
/// habitante subir de poder sem parar (uma populacao que nunca morre de velhice treinando por
/// horas). O molde diz quanto poder o habitante tem; a pose de treino e so a pose. Ver o corte
/// em `Treinar`.
///
/// ============================ O TIQUE BARATO ============================
/// Zona sem jogador ja dorme inteira (`MenteDormindo`). Zona com jogador: quem esta a mais de
/// `raioDeAtencaoTiles` de TODOS eles pensa um tique a cada `divisorDeLonge`, com o relogio da
/// mente andando os N tiques de uma vez -- as duracoes da rotina continuam em segundos reais, e
/// so o passo (que e por tique) fica mais lento, o que ninguem ve de tao longe.
/// =================================================================================================
/// </summary>
public sealed partial class GameServer
{
	private RotinaConfig _rotina = new();
	private readonly Dictionary<ulong, Habitat> _habitats = new();
	private ulong _tiquesDosCorpos;

	/// <summary>A bancada troca a config (durações curtas, chances cheias) antes de forjar os corpos.</summary>
	internal RotinaConfig RotinaDeTeste { get => _rotina; set => _rotina = value; }

	/// <summary>
	/// (2026-10-19) DEFEITO INJETADO (`--patriarcateste`): o molde que nao vagueia ganha a rotina de todo habitante -- o Grande Patriarca
	/// passeia e aceita spar. Lido na linha que monta a rotina (`TicarARotina`). Falso em jogo, sempre.
	/// </summary>
	internal static bool QuemNaoVagueiaPasseiaDeTeste;

	private void CarregarRotina()
	{
		const string caminho = "res://Assets/Data/rotina.json";
		if (!Godot.FileAccess.FileExists(caminho))
		{
			GD.PushWarning("[server] sem rotina.json -- a vida diaria dos habitantes usa os padroes do codigo");
			return;
		}
		try { _rotina = RotinaConfig.Ler(Godot.FileAccess.GetFileAsString(caminho)); }
		catch (Exception e)
		{
			GD.PushError($"[server] rotina.json ilegivel ({e.Message}) -- padroes do codigo");
			_rotina = new RotinaConfig();
			return;
		}
		int ruins = 0;
		foreach (string p in _rotina.Problemas()) { GD.PushError($"[server] rotina.json: {p}"); ruins++; }
		RotinaConfig r = _rotina;
		GD.Print($"[server] rotina dos habitantes: ocio {r.OciosoMin:0}-{r.OciosoMax:0} s, conversa "
			   + $"{r.ConversaMin:0}-{r.ConversaMax:0} s (raio {r.RaioDeConversaTiles} tiles), spar ate {r.SparMax:0} s, "
			   + $"{r.Frases.Conversa.Length} frases de conversa | espalhamento: regiao {r.Espalhamento.LadoDaRegiaoEmTiles} "
			   + $"tiles, distancia minima {r.Espalhamento.DistanciaMinimaEmTiles} | longe: 1 tique a cada "
			   + $"{r.DivisorDeLonge} alem de {r.RaioDeAtencaoTiles} tiles"
			   + (ruins > 0 ? $"  <<< {ruins} problema(s)" : ""));
	}

	/// <summary>
	/// O HABITAT DA ZONA, levantado na primeira vez que alguem nasce nela e guardado. Obras que
	/// subirem depois nao o mudam: a vaga e conferida de novo na hora (`PontoLivrePerto`).
	/// </summary>
	private Habitat? HabitatDaZona(ZoneKey zona)
	{
		if (_habitats.TryGetValue(zona.Hash, out Habitat? pronto)) return pronto;
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(zona);
		if (mapa == null) return null;
		ulong t0 = Time.GetTicksUsec();
		Vec2 berco = PontoDeNascimento(zona);
		int cx = (int)MathF.Floor(berco.X / ZoneCollision.TileSize);
		int cy = (int)MathF.Floor(berco.Y / ZoneCollision.TileSize);
		Habitat h = Habitat.Levantar(mapa, cx, cy, _rotina.Espalhamento,
									 Espaco.Misturar(SeedDoUniverso, Espaco.Hash64(zona.Name), 0));
		_habitats[zona.Hash] = h;
		GD.Print($"[server] habitat de {zona.Name}: {h.Celulas:N0} celulas navegaveis, {h.Vagas:N0} vagas em "
			   + $"{h.Regioes} regioes ({(Time.GetTicksUsec() - t0) / 1000.0:0.0} ms)");
		return h;
	}

	/// <summary>A bancada troca a config e precisa levantar o habitat de novo com ela.</summary>
	internal void EsquecerHabitatsDeTeste() => _habitats.Clear();

	/// <summary>
	/// ESTE HABITANTE ESTA LONGE DE TODO JOGADOR DA ZONA? So habitante conta: chefe, clone e corpo
	/// possuido pensam todo tique, porque o que eles fazem e visto (ou medido) de longe.
	/// </summary>
	private bool LongeDeTodos(ServerPlayer npc)
	{
		if (!EhNpcDoMundo(npc) || npc.Papel is not { Pacifico: true } || npc.DonoDoClone != 0) return false;
		float raio = _rotina.RaioDeAtencaoTiles * ZoneCollision.TileSize;
		foreach (ServerPlayer o in ZoneList(npc.Zone.Hash))
			if (EhJogador(o) && NoRaioDoHabitante447(npc.Zone, npc.Pos, o.Pos, raio)) return false;
		return true;
	}

	// (2026-12-18, o pedido 447) O habitante visivel pela margem oposta tambem anda e aparece a cada tique.
	// Evitar a busca de mapa para os pares internos e a consulta a carta se o raio nao alcanca a outra borda.
	private bool NoRaioDoHabitante447(ZoneKey zona, Vec2 de, Vec2 ate, float raio)
	{
		Vec2 d = ate - de;
		if (d.LengthSquared <= raio * raio) return true;
		if (MathF.Min(de.X, ate.X) > raio && MathF.Min(de.Y, ate.Y) + MoveRules.FeetOffsetY > raio) return false;
		const int t = ZoneCollision.TileSize;
		if (MapaDaZonaOuCatalogo(zona) is not { } mapa) return false;
		if (MathF.Abs(d.X) < mapa.Width * t - raio && MathF.Abs(d.Y) < mapa.Height * t - raio) return false;
		return Espaco.EhPlaneta(zona) && (MoveRules.Perto447(mapa, de, ate) - de).LengthSquared <= raio * raio;
	}

	/// <summary>
	/// UM TIQUE DA VIDA DIARIA. Devolve TRUE quando o cerebro de combate deve assumir (spar): a presa
	/// e o parceiro. FALSE = a rotina ja moveu ou parou o corpo neste tique.
	/// </summary>
	private bool TicarARotina(ServerPlayer npc, double dtDaMente, double dtDoPasso,
							  out ServerPlayer? presa, out Vec2 destino)
	{
		presa = null;
		destino = npc.Pos;
		// QUEM NAO E HABITANTE so passeia (ver `Rotina.SoPasseia`): o chefe sem presa anda por ai,
		// como o corpo antigo andava, e nao entra na vida social do povo.
		// (2026-10-19) E QUEM NAO VAGUEIA FICA NO LUGAR DELE (`"vagueia": false` no molde, o Grande Patriarca de Namek): sem passeio
		// e sem spar -- ver `Rotina.Parado`.
		Rotina r = npc.Rotina ??= new Rotina(_rotina, npc.Papel?.Semente ?? (ulong)npc.Id, npc.Id,
											 soPasseia: npc.Papel is not { Pacifico: true }, conversas: ConversaDaAlma(npc),
											 parado: !QuemNaoVagueiaPasseiaDeTeste && npc.Papel is { Molde.Vagueia: false });
		Arredores a = LerArredores(npc, r);
		Ordem o = r.Tique(dtDaMente, a);
		// (2026-10-17) COM TORNEIO NO AR, O PALCO E SO DOS DOIS DA VEZ: o passeio desvia dele -- ver `ForaDoPalcoDoTorneio`.
		o = ForaDoPalcoDoTorneio(npc, o);

		// PAREAMENTO -- as duas chamadas que so o servidor pode fazer, porque so ele ve os dois.
		if (o.Chamar != 0)
		{
			ServerPlayer? outro = CorpoNaZona(npc, o.Chamar);
			if (outro?.Rotina == null || !outro.Rotina.Chamado(npc.Id, r.PrazoDaConversa))
				r.Interromper("conversa: ele nao quis");
		}
		if (o.Convidar != 0)
		{
			ServerPlayer? outro = CorpoNaZona(npc, o.Convidar);
			bool aceitou = outro?.Rotina != null && outro.Rotina.Convite(npc.Id, RazaoDePoder(npc, outro));
			r.Resposta(aceitou);
		}

		if (o.Falar is { Length: > 0 } frase) Falar(npc, Protocol.Fala.Diz, frase);
		if (npc.Ficha.train != o.Treinar) npc.Ficha.train = o.Treinar;
		if (_diagIa && !string.Equals(r.Porque, npc.PorqueDaRotina, StringComparison.Ordinal))
		{
			npc.PorqueDaRotina = r.Porque;
			GD.Print($"[rotina] {npc.Name}: {r.Afazer} ({r.Porque})" + (r.Parceiro != 0 ? $" com #{r.Parceiro}" : ""));
		}

		if (o.Lutar != 0 && CorpoNaZona(npc, o.Lutar) is { } parceiro && !EhCadaver(parceiro))
		{
			presa = parceiro;
			destino = parceiro.Pos;
			// (v0.2.1) O SPAR E TREINO, E O CEREBRO FICA SABENDO: sem golpe especial -- ver `Cerebro.LutaDeTreino`.
			if (npc.Cerebro is { } quemTreina) quemTreina.LutaDeTreino = true;
			return true;
		}

		// O CORPO E DA ROTINA neste tique: um passo (ou a parada) pelo mesmo funil do cerebro -- o
		// atuador inteiro, e nao so o passo, porque a agua pode pedir "decolar" ou "nadar" (ver abaixo).
		var c = new Comando { Rumo = o.Rumo, Olhar = o.Olhar };
		c = AtravessarAgua(npc, c, dtDoPasso);
		AplicarComando(npc, c, dtDoPasso);
		npc.QuisAndar = o.Rumo.LengthSquared > 1e-6f;
		return false;
	}

	/// <summary>
	/// A AGUA PRA QUEM E DA ROTINA -- o MESMO filtro do cerebro de luta (`Travessia`), com os mesmos
	/// numeros que os verbs cobram. O habitante jogado num lago por um jogador nada ate a margem (ou
	/// decola, se souber voar, e pousa no seco), e volta ao que estava fazendo.
	///
	/// So monta a percepcao (e le as capacidades) quando ha agua na historia: no seco, sem passo
	/// barrado e no chao, e um `if` e nada mais -- a rotina roda pra todo habitante, todo tique.
	/// </summary>
	private Comando AtravessarAgua(ServerPlayer npc, Comando c, double dt)
	{
		if (npc.CarenciaDeAgua > 0) npc.CarenciaDeAgua -= dt;
		bool naAgua = PesNaAgua(npc);
		if (!naAgua && !npc.BarradoPelaAgua && !npc.Voando) return c;

		var p = new Percepcao
		{
			Minha = npc.Pos, EstouVoando = npc.Voando, Ki = npc.Ficha.Ki,
			Caido = npc.Ficha.KO || EhCadaver(npc), Arremessado = npc.TiquesDeVoo > 0,
			NaAgua = naAgua, EstouNadando = npc.Nadando, BarradoPelaAgua = npc.BarradoPelaAgua,
			RumoDaMargem = RumoDaMargem(npc),
		};
		Capacidades cap = npc.Perfil.Filtrar(new Capacidades
		{
			PodeVoar = PodeVoar(npc),
			CustoDeDecolar = Voo.CustoParaLigar(HabilidadeDeVoo(npc), npc.VooRapido),
			KiParaNadar = Nado.KiParaComecar(npc.Ficha.MaxKi, npc.Ficha.KiMod, npc.Ficha.swimmastery),
		});
		// NO LAGO O PASSEIO NAO VALE: um habitante jogado na agua nao tem o que fazer la dentro -- o ponto
		// de passeio dele e do seco, e nadar ate ele (e depois ate o proximo) e ficar dando voltas no
		// lago. Com os pes na agua o rumo da rotina e apagado, e a `Travessia` poe o da margem no lugar.
		if (naAgua) c = c with { Rumo = Vec2.Zero };
		Comando pronto = Travessia.Atravessar(p, cap, c, ref npc.CarenciaDeAgua, pousarNoSeco: true, out string? porque);
		if (porque != null && _diagIa && !string.Equals(porque, npc.PorqueDaRotina, StringComparison.Ordinal))
		{
			npc.PorqueDaRotina = porque;
			GD.Print($"[rotina] {npc.Name}: {porque}");
		}
		return pronto;
	}

	/// <summary>
	/// (2026-10-16) A CONVERSA DA ALMA: a do Inferno pra quem nasceu la, a do alem pra quem nasceu no Outro Mundo ou no Ceu; nulo (a de
	/// todo habitante) pra quem nao e alma. Pelo BERCO e nao pela zona de agora: a rotina e montada uma vez so.
	/// </summary>
	private string[]? ConversaDaAlma(ServerPlayer npc) =>
		npc.Papel is not { Molde.Alma: true } ? null
		: string.Equals(npc.Berco.Natal, Alem.ZonaDoInferno, StringComparison.OrdinalIgnoreCase) ? _rotina.Frases.ConversaDoInferno
		: _rotina.Frases.ConversaDoAlem;

	private Arredores LerArredores(ServerPlayer npc, Rotina r)
	{
		Fighter f = npc.Ficha;
		int vizinho = 0;
		Vec2 doVizinho = npc.Pos;
		if (r.PrecisaDeVizinho && HabitanteLivrePerto(npc) is { } v) { vizinho = v.Id; doVizinho = v.Pos; }
		ServerPlayer? parceiro = r.Parceiro != 0 ? CorpoNaZona(npc, r.Parceiro) : null;
		return new Arredores
		{
			Minha = npc.Pos,
			VidaFrac = f.HP / 100.0,
			MeuPoder = Finito(f.expressedBP),
			// (2026-10-16) CAIDO E O NOCAUTEADO E O CADAVER -- e nao todo morto. A ALMA do Outro Mundo e um morto de pe (`EhCadaver` e a
			// regra do "morto luta como vivo" da v0.3.2): lendo o `dead` cru, ela ficaria parada pra sempre e ninguem conversaria com ela.
			Caido = f.KO || EhCadaver(npc),
			Bloqueado = npc.QuisAndar && !npc.Moving,
			VizinhoLivre = vizinho,
			DoVizinho = doVizinho,
			ParceiroPresente = parceiro != null && !EhCadaver(parceiro),
			DoParceiro = parceiro?.Pos ?? npc.Pos,
			VidaDoParceiro = (parceiro?.Ficha.HP ?? 100) / 100.0,
			ParceiroCaido = parceiro is { } pc && (pc.Ficha.KO || EhCadaver(pc)),
			AfazerDoParceiro = parceiro?.Rotina?.Afazer ?? Afazer.Ocioso,
			ParceiroDoParceiro = parceiro?.Rotina?.Parceiro ?? 0,
		};
	}

	/// <summary>
	/// O HABITANTE LIVRE MAIS PERTO ao alcance de conversa -- so ocioso ou passeando, vivo e de pe.
	/// E a unica varredura da rotina, e ela so acontece no tique da decisao.
	/// </summary>
	private ServerPlayer? HabitanteLivrePerto(ServerPlayer npc)
	{
		float raio = _rotina.RaioDeConversaTiles * ZoneCollision.TileSize;
		float perto = raio * raio;
		ServerPlayer? melhor = null;
		foreach (ServerPlayer o in ZoneList(npc.Zone.Hash))
		{
			if (o.Id == npc.Id || !EhNpcDoMundo(o) || o.Papel is not { Pacifico: true }) continue;
			if (EhCadaver(o) || o.Ficha.KO || o.DonoDoClone != 0) continue;
			if (o.Rotina is not { Afazer: Afazer.Ocioso or Afazer.Passeando }) continue;
			// QUEM TEM PRESA NAO ESTA LIVRE: o habitante provocado por um jogador esta "ocioso" so na
			// rotina (ela foi interrompida); o corpo esta lutando. Chama-lo pra conversa o faria aceitar
			// e ser interrompido de novo no tique seguinte, num vaivem que a bancada viu.
			if (PresaDoNpc(o) != null) continue;
			float d2 = (o.Pos - npc.Pos).LengthSquared;
			if (d2 >= perto) continue;
			perto = d2;
			melhor = o;
		}
		return melhor;
	}

	private ServerPlayer? CorpoNaZona(ServerPlayer npc, int id) =>
		_players.TryGetValue(id, out ServerPlayer? o) && o.Zone.Hash == npc.Zone.Hash ? o : null;

	/// <summary>Poder de quem convida sobre o do convidado -- a "inteligencia minima" da recusa.</summary>
	private static double RazaoDePoder(ServerPlayer convida, ServerPlayer convidado) =>
		Finito(convida.Ficha.expressedBP) / Math.Max(1, Finito(convidado.Ficha.expressedBP));
}
