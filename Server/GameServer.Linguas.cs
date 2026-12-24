using Godot;
using Jandirus.Core.Races;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;

namespace Jandirus.Server;

/// <summary>
/// AS LINGUAS NO SERVIDOR (2026-10-27) -- os pedidos 118 e 121 do dono; a regra pura e `Core/Races/Linguas.cs`.
///   * A LINGUA DO SAY: cada corpo fala na que escolheu no botao do chat (`lingua_falar:&lt;id&gt;`), e so numa que ele sabe inteira; quem
///     nunca escolheu fala a Galactica. Cada ouvinte a le pela maestria DELE (`Mandar`, `GameServer.Chat.cs`) -- e aprende um pouco ouvindo.
///     (2026-11-01, o pedido 221) A fala chega SEM a etiqueta da lingua, e o HABITANTE de cada planeta fala a nativa dele (`LinguaDoHabitante`).
///   * O ENSINO: um gesto pra quem esta colado (`lingua_ensinar`), a oferta espera o "sim" (`lingua_aceitar` / `lingua_recusar`) -- a
///     lingua NATIVA de quem ensina, +10% na hora e 2x pra sempre, uma vez por lingua.
///   * O PACOTE (`S2C.Linguas`): a lingua do say e a maestria de cada lingua que o corpo conhece, pro botao e pro cartao da aba Stats.
///   * AS ESFERAS DE NAMEK (o pedido 121): o Porunga so atende quem sabe 75% da lingua namekuseijin (`PorQueNaoFalaComOPorunga`).
/// </summary>
public sealed partial class GameServer
{
	/// <summary>(`--linguasteste`) A LINGUA DE NAMEK VALE NAS ESFERAS NESTE PROCESSO DE BANCADA -- a familia dela a pede. O jogo nao le isto.</summary>
	internal static bool LinguaDeNamekNaBancadaDeTeste;

	/// <summary>A lingua do say de cada corpo (id -> lingua); quem nao esta aqui fala a Galactica.</summary>
	private readonly Dictionary<int, string> _linguaDaFala = [];

	/// <summary>A oferta de ensino de lingua esperando o "sim" do aluno: quem ensina, a lingua e o prazo (ms).</summary>
	private readonly Dictionary<int, (int Mestre, string Lingua, long Ate)> _licaoDeLingua = [];

	internal const string VerboDaLinguaFalar = "lingua_falar:", VerboDaLinguaEnsinar = "lingua_ensinar",
		VerboDaLinguaAceitar = "lingua_aceitar", VerboDaLinguaRecusar = "lingua_recusar";

	/// <summary>Quanto a oferta de ensino espera o "sim" (ms).</summary>
	private const long MsDaOfertaDeLingua = 60_000;

	/// <summary>Este id saiu do mundo: a lingua do say escolhida e a licao pendente somem com ele (id se reusa -- ver `_aoEsquecer`).</summary>
	private void EsquecerAsLinguas(int id)
	{
		_linguaDaFala.Remove(id);
		_licaoDeLingua.Remove(id);
	}

	/// <summary>A LINGUA DO SAY deste corpo agora: a escolhida, se ele ainda a sabe inteira; senao, a Galactica.</summary>
	private string LinguaDaFala(ServerPlayer pl) =>
		_linguaDaFala.TryGetValue(pl.Id, out string? l) && Linguas.PodeFalar(pl.Ficha, l) ? l : Linguas.Galactica;

	/// <summary>
	/// (2026-11-01, o pedido 221) A LINGUA DO HABITANTE: *"faça npcs de cada planeta falar na lingua nativa deles"*. O NPC que mora num planeta
	/// (o `Cidadao`: o habitante, o Rei Vegeta, o Patriarca) fala no say a nativa da raca dele, e cada ouvinte a le pela maestria
	/// DELE -- e aprende ouvindo, como com a fala de uma pessoa. Nulo pra quem nao e habitante: chefe de saga, vilao, lutador de torneio,
	/// soldado e bicho continuam na Galactica, e as almas do Outro Mundo e do Inferno tambem (nao sao de planeta nenhum).
	/// (2026-12-09, o pedido 354) ...E O KAIOSHIN NAO: *"os kaioshins vao ser os unicos npcs q todos entendem oq eles falam pois eles
	/// normalmente se comunicam pela lingua galatica ja q eles sao deuses"* -- a nativa dele e a dos Deuses se aprendem PEDINDO, pelo menu E.
	/// </summary>
	private static string? LinguaDoHabitante(ServerPlayer a) =>
		a.Peer == null && a.Papel is { Tipo: Jandirus.Core.Npc.TipoDeNpc.Cidadao, Molde: { Alma: false, Id: not Linguas.MoldeDoKaioshin } }
			? Linguas.Nativas(a.Ficha).First() : null;

	/// <summary>As linguas que o botao do chat oferece, na ordem em que ele as alterna: a Galactica, as nativas, a dos Deuses e as aprendidas inteiras.</summary>
	private static List<string> LinguasQueFala(Fighter f)
	{
		List<string> l = [Linguas.Galactica, .. Linguas.Nativas(f)];
		if (Linguas.PodeFalar(f, Linguas.DosDeuses) && !l.Contains(Linguas.DosDeuses)) l.Add(Linguas.DosDeuses);
		foreach ((string lingua, double m) in f.Linguas)
			if (m >= 1 && !l.Contains(lingua)) l.Add(lingua);
		return l;
	}

	/// <summary>O canal de verbos das linguas (despachado em `GameServer.Raciais.cs`). Falso = o id nao e daqui.</summary>
	private bool UsarVerboDeLingua(ServerPlayer pl, string id)
	{
		if (id.StartsWith(VerboDaLinguaFalar, StringComparison.Ordinal)) { EscolherLinguaDaFala(pl, id[VerboDaLinguaFalar.Length..]); return true; }
		switch (id)
		{
			case VerboDaLinguaEnsinar: OferecerLingua(pl); return true;
			case VerboDaLinguaAceitar: ResponderALingua(pl, aceitou: true); return true;
			case VerboDaLinguaRecusar: ResponderALingua(pl, aceitou: false); return true;
			default: return false;
		}
	}

	/// <summary>O BOTAO DO CHAT: troca a lingua do say. Recusa a que o corpo nao sabe inteira.</summary>
	private void EscolherLinguaDaFala(ServerPlayer pl, string lingua)
	{
		if (!Linguas.PodeFalar(pl.Ficha, lingua))
		{
			Avisar(pl, $"você ainda não fala a língua {Linguas.NomeDe(lingua)} ({Linguas.Maestria(pl.Ficha, lingua) * 100:0.#}%).");
			MandarLinguas(pl);
			return;
		}
		if (lingua == Linguas.Galactica) _linguaDaFala.Remove(pl.Id);
		else _linguaDaFala[pl.Id] = lingua;
		Avisar(pl, $"você passa a falar na língua {Linguas.NomeDe(lingua)}.");
		MandarLinguas(pl);
	}

	/// <summary>
	/// O GESTO DE ENSINAR: a lingua NATIVA de quem ensina (a primeira que o aluno ainda nao sabe inteira e nao foi ensinado), pra quem esta
	/// colado na frente. A oferta espera o "sim" do aluno.
	/// </summary>
	private void OferecerLingua(ServerPlayer mestre)
	{
		ServerPlayer? aluno = QuemEstaNaFrente(mestre, _ => true);
		if (aluno == null || !EhPessoa(aluno)) { Avisar(mestre, "não há ninguém na sua frente pra aprender a sua língua."); return; }
		// (2026-10-27) nem lingua se ensina entre personagens do mesmo IP (o pedido 110) -- ver `GameServer.MesmoIp.cs`
		if (MesmoIp(mestre, aluno)) { Avisar(mestre, FraseDoMesmoIp); return; }
		string? lingua = Linguas.Nativas(mestre.Ficha).FirstOrDefault(
			l => Linguas.Maestria(aluno.Ficha, l) < 1 && !aluno.Ficha.LinguasEnsinadas.Contains(l));
		if (lingua == null)
		{
			Avisar(mestre, $"{aluno.NomeVisto} já sabe a sua língua, ou já foi ensinado nela.");
			return;
		}
		_licaoDeLingua[aluno.Id] = (mestre.Id, lingua, NowMs() + MsDaOfertaDeLingua);
		AnotarOsNomes(mestre, aluno);
		Avisar(mestre, $"você se oferece pra ensinar a língua {Linguas.NomeDe(lingua)} a {aluno.NomeVisto}.");
		Avisar(aluno, $"{mestre.NomeVisto} se oferece pra te ensinar a língua {Linguas.NomeDe(lingua)}: +10% na hora e você passa a aprendê-la "
					  + "2x mais rápido, pra sempre. Use \"Aceitar a língua ensinada\" (aba Other) em 60 s.");
	}

	/// <summary>A RESPOSTA DO ALUNO. A oferta e conferida de novo: quem ensina ainda tem de estar por perto.</summary>
	private void ResponderALingua(ServerPlayer aluno, bool aceitou)
	{
		if (!_licaoDeLingua.Remove(aluno.Id, out var oferta) || NowMs() > oferta.Ate)
		{
			Avisar(aluno, "ninguém está te ensinando uma língua agora.");
			return;
		}
		_players.TryGetValue(oferta.Mestre, out ServerPlayer? mestre);
		if (!aceitou)
		{
			Avisar(aluno, $"você decide não aprender a língua {Linguas.NomeDe(oferta.Lingua)} agora.");
			// (2026-12-24, o pedido 484) o nome da oferta
			if (mestre != null) Avisar(mestre, $"{NomeNoConvite(mestre, aluno)} não quis aprender a língua {Linguas.NomeDe(oferta.Lingua)}.");
			return;
		}
		if (mestre == null || mestre.Zone.Hash != aluno.Zone.Hash
			|| Vec2.Distance(mestre.Pos, aluno.Pos) > 2 * ZoneCollision.TileSize)
		{
			Avisar(aluno, "quem ia te ensinar não está mais por perto.");
			return;
		}
		if (!Linguas.Ensinar(aluno.Ficha, oferta.Lingua))
		{
			Avisar(aluno, $"você já sabe a língua {Linguas.NomeDe(oferta.Lingua)}, ou já foi ensinado nela.");
			return;
		}
		Avisar(aluno, $"{mestre.NomeVisto} te ensina a língua {Linguas.NomeDe(oferta.Lingua)}: agora você a entende "
					  + $"{Linguas.Maestria(aluno.Ficha, oferta.Lingua) * 100:0.#}%, e a aprende 2x mais rápido.");
		Avisar(mestre, $"você ensinou a língua {Linguas.NomeDe(oferta.Lingua)} a {aluno.NomeVisto}.");
		MandarLinguas(aluno);
	}

	/// <summary>
	/// O PACOTE DAS LINGUAS: a do say, e cada lingua que o corpo conhece (as que ele fala inteiras e as que esta aprendendo) com a maestria e
	/// se foi ensinado nela. Sai quando muda (a escolha, o ensino) e, pra quem esta aprendendo ouvindo, junto da ficha lenta.
	/// </summary>
	private void MandarLinguas(ServerPlayer pl)
	{
		EscutaDoPacoteDasLinguas?.Add(pl.Id);   // (2026-12-09, o pedido 354) antes da porta do Peer: o corpo da bancada nao tem tela
		if (pl.Peer == null) return;
		List<string> fala = LinguasQueFala(pl.Ficha);
		List<string> todas = [.. fala, .. pl.Ficha.Linguas.Keys.Where(l => !fala.Contains(l)).OrderBy(l => l, StringComparer.Ordinal)];
		var w = Protocol.Begin(Protocol.S2C.Linguas);
		w.Put(LinguaDaFala(pl));
		w.Put((byte)Math.Min(todas.Count, 255));
		foreach (string l in todas.Take(255))
		{
			w.Put(l);
			w.Put((float)Linguas.Maestria(pl.Ficha, l));
			w.Put(pl.Ficha.LinguasEnsinadas.Contains(l));
		}
		pl.Peer.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>
	/// (o pedido 121) O PORUNGA SO ATENDE QUEM FALA A LINGUA DOS NAMEKUSEIJINS: 75% dela. Vazio = atende. Quem chama e o funil das esferas de
	/// Namek (o chamado e o desejo).
	/// </summary>
	private static string PorQueNaoFalaComOPorunga(ServerPlayer pl)
	{
		double m = Linguas.Maestria(pl.Ficha, Linguas.Namekuseijin);
		return m >= Linguas.MaestriaDasEsferasDeNamek
			? ""
			: $"as esferas de Namek só respondem a quem fala a língua dos Namekuseijins: é preciso entender "
			  + $"{Linguas.MaestriaDasEsferasDeNamek * 100:0}% dela, e você entende {m * 100:0.#}%.";
	}

	// =====================================================================
	// (2026-10-29) OS CARGOS QUE FALAM TODAS AS LINGUAS -- o pedido 170
	// =====================================================================
	/// <summary>
	/// O dono: *"faça com q quem é do rank anjo, deus da destruiçao, ou qualquer nivel de kaio (grande kaio, kaioshin, kaio do norte etc),
	/// saiba falar todas as linguas do unvierso em 100%"*. Os oito cargos, pela chave deste port (o Rei Yemma e o Guardiao nao sao Kaio).
	/// </summary>
	private static readonly string[] CargosQueFalamTodasAsLinguas = ["angel", "godofdestruction", "grandkai", "kaioshin", "nkai", "skai", "ekai", "wkai"];

	/// <summary>TODAS AS LINGUAS DO UNIVERSO: a nativa de cada raca do jogo (`Linguas.NativaDaRaca`) e a dos Deuses. A Galactica todos ja sabem.</summary>
	private IEnumerable<string> LinguasDoUniverso() =>
		(_racas?.Protos.Keys ?? Enumerable.Empty<string>()).Select(Linguas.NativaDaRaca).Append(Linguas.DosDeuses).Distinct(StringComparer.Ordinal);

	/// <summary>
	/// QUEM TEM UM DOS OITO CARGOS PASSA A FALAR TODAS, inteiras: a maestria vai pra ficha como a de uma lingua aprendida -- e, como a lingua
	/// dos Deuses, fica (perder o cargo nao desaprende). Chamada pelo `ConferirALingua`, que roda no login e na coroacao.
	/// </summary>
	private void ConferirTodasAsLinguas(ServerPlayer pl)
	{
		if (!CargosQueFalamTodasAsLinguas.Contains(CargoDe(pl.Conta), StringComparer.OrdinalIgnoreCase)) return;
		List<string> novas = [.. LinguasDoUniverso().Where(l => !Linguas.PodeFalar(pl.Ficha, l))];
		if (novas.Count == 0) return;
		foreach (string l in novas) pl.Ficha.Linguas[l] = 1;
		Persistir(pl);
		MandarLinguas(pl);
		Avisar(pl, "o seu cargo abre todas as línguas do universo: agora você fala cada uma delas por inteiro.");
		GD.Print($"[server] {pl.Name} fala todas as linguas pelo cargo '{CargoDe(pl.Conta)}' (+{novas.Count})");
	}

	// =====================================================================
	// (2026-12-09, o pedido 354) O NPC QUE ENSINA A LINGUA DELE -- o habitante (a nativa) e o Kaioshin (a nativa e a dos Deuses)
	// =====================================================================
	// O dono: *"e adicione uma opcoes em npcs ao qual eles possam assim como treinar spar com vc, ensinar a lingua natal deles assim como um
	// player pode te ensinar [...] a chance do npc aceitar isso depende do karma e da reputacao naquele planeta"*. O botao, a chance e as
	// falas moram em `Races.Linguas`; aqui ficam quem pede, quem ensina, a recusa do dia e a licao (a mesma do jogador: `Linguas.Ensinar`).

	/// <summary>(`--linguasteste`) O DADO DO PEDIDO, de 0 a 1 (ensina quando fica abaixo da chance). Nulo em jogo: o `_rng`.</summary>
	internal static double? DadoDaLinguaDoNpcDeTeste;

	/// <summary>(`--linguasteste`) O DIA DO MUNDO da recusa e da comparacao. Nulo em jogo: o `DiaDoMundo` (24 minutos reais).</summary>
	internal static long? DiaDaLinguaDeTeste;

	/// <summary>(`--linguasteste`) Quem recebeu o pacote das linguas (`MandarLinguas`), antes da porta do Peer. Nulo em jogo.</summary>
	internal static List<int>? EscutaDoPacoteDasLinguas;

	/// <summary>
	/// A RECUSA LEMBRADA ("assinatura|lingua" -> o dia do mundo do "nao"): no mesmo dia a mesma lingua nao se pede de novo a NPC nenhum --
	/// sem isto, clicar ate o dado cair viraria a chance numa fila. So na memoria (um reinicio a esquece); a vaga reciclada a esquece
	/// (`EsquecerAAssinaturaNoMundo`).
	/// </summary>
	private readonly Dictionary<string, long> _recusaDaLinguaDoNpc = new(StringComparer.Ordinal);

	private static string ChaveDaRecusaDaLingua(string sig, string lingua) => $"{sig}|{lingua}";

	/// <summary>A vaga perdeu (ou ganhou) um personagem: os "nao" que ele ouviu vao com ele (`GameServer.VagaReciclada.cs`).</summary>
	private void EsquecerAsRecusasDaLingua(string sig)
	{
		foreach (string chave in _recusaDaLinguaDoNpc.Keys.Where(k => k.StartsWith(sig + "|", StringComparison.Ordinal)).ToList())
			_recusaDaLinguaDoNpc.Remove(chave);
	}

	/// <summary>
	/// O KAIOSHIN DE VERDADE: NPC do mundo do molde dos Kaioshins, vivo, sem posse e sem ser copia (a lembranca da mente tem `DonoDoClone`)
	/// -- as mesmas exclusoes do `HabitanteDeAmizade`.
	/// </summary>
	private static bool EhOKaioshin(ServerPlayer o) =>
		EhNpcDoMundo(o) && o.Papel?.Molde.Id == Linguas.MoldeDoKaioshin && o.DonoDoClone == 0 && o.CerebroDaPosse == null && !o.Ficha.dead;

	/// <summary>O Kaioshin que a tecla E deste jogador alcanca agora: o mais perto, de pe, na caixa de dois tiles por eixo (como o habitante).</summary>
	private ServerPlayer? KaioshinDaConversa(ServerPlayer pl)
	{
		ServerPlayer? melhor = null;
		float perto = float.MaxValue;
		foreach (ServerPlayer o in ZoneList(pl.Zone.Hash))
		{
			if (o == pl || o.Ficha.KO || !AoAlcanceDaTeclaE(pl, o) || !EhOKaioshin(o)) continue;
			float d = (o.Pos - pl.Pos).LengthSquared;
			if (d >= perto) continue;
			perto = d;
			melhor = o;
		}
		return melhor;
	}

	/// <summary>
	/// QUEM O CLIQUE DO "APRENDER A LINGUA" ACHA. Decide o menu que o apontador mostrou a este corpo: o do habitante (ou do amigo) e
	/// respondido pelo habitante (`MoradorDoClique`, com a folga), mesmo com um Kaioshin colado; o do Kaioshin, pelo Kaioshin ao alcance
	/// ou -- o menu ja estava aberto e ele deu um passo -- pelo corpo apontado, ainda dentro da `Amizade.FolgaDoMenuAberto` (o molde do
	/// `RivalDoClique`). Sem apontador deste corpo: o Kaioshin ao alcance e, senao, o habitante.
	/// </summary>
	private ServerPlayer? NpcQueEnsinaDoClique(ServerPlayer pl)
	{
		bool apontou = _divinoApontado.TryGetValue(pl.Id, out (ServerPlayer Quem, int Corpo, string Tipo) visto) && ReferenceEquals(visto.Quem, pl);
		if (apontou && MenuDeMorador(visto.Tipo)) return MoradorDoClique(pl);
		if (KaioshinDaConversa(pl) is { } perto) return perto;
		if (!apontou || visto.Tipo != Linguas.TipoDoKaioshin) return MoradorDoClique(pl);
		if (!_players.TryGetValue(visto.Corpo, out ServerPlayer? kai) || kai.Ficha.KO || !EhOKaioshin(kai)) return null;
		float folga = Jandirus.Core.Tech.Interacoes.Alcance + Jandirus.Core.Npc.Amizade.FolgaDoMenuAberto;
		return kai.Zone.Hash == pl.Zone.Hash && Math.Abs(kai.Pos.X - pl.Pos.X) <= folga && Math.Abs(kai.Pos.Y - pl.Pos.Y) <= folga ? kai : null;
	}

	/// <summary>
	/// AS LINGUAS QUE ESTE NPC ENSINA A ESTE JOGADOR: a nativa dele (as duas, no meio-Saiyajin) e, no Kaioshin, a dos Deuses -- so as que o
	/// jogador ainda nao sabe inteiras e em que nunca foi ensinado (a licao e uma por lingua: a de um jogador e a de um NPC sao a mesma).
	/// </summary>
	private static List<string> LinguasQueONpcEnsina(ServerPlayer npc, ServerPlayer pl)
	{
		IEnumerable<string> sabe = Linguas.Nativas(npc.Ficha);
		if (EhOKaioshin(npc)) sabe = sabe.Append(Linguas.DosDeuses);
		return [.. sabe.Where(l => Linguas.Maestria(pl.Ficha, l) < 1 && !pl.Ficha.LinguasEnsinadas.Contains(l))];
	}

	/// <summary>
	/// "APRENDER A LINGUA" (a tecla E do habitante e do Kaioshin, `Forma.Lista`): sem argumento, a pergunta -- o servidor responde as linguas
	/// que aquele NPC ensina a este jogador (`S2C.Escolhas`); com ela, o pedido. O NPC ocupado ou em luta nao ensina (a guarda do "Treinar").
	/// A chance e do karma do corpo e da reputacao da conta com o povo do planeta em que o NPC NASCEU (`Linguas.ChanceDeEnsinar`); o "nao"
	/// vale ate o fim do dia do mundo. A fala do NPC sai pelo `Falar` (o habitante na nativa dele, o Kaioshin na Galactica) e a narracao do
	/// resultado pelo `Avisar` -- nenhuma diz numero, karma ou reputacao. A licao e a de um jogador (`Linguas.Ensinar`: +10% e 2x pra sempre).
	/// </summary>
	private void PedirALinguaAoNpc(ServerPlayer pl, string arg)
	{
		string? recusa = PorQueNaoConversa(pl);
		ServerPlayer? npc = recusa == null ? NpcQueEnsinaDoClique(pl) : null;
		// O NPC OCUPADO OU EM LUTA nao para pra dar aula: a mesma guarda do "Treinar" (`PedirOTreinoDeAmizade`), e nenhuma recusa se grava
		if (npc != null && (TreinoDeAmizadeDe(npc) != null || npc.Rotina is { Afazer: Jandirus.Core.Ai.Afazer.Sparring } || PresaDoNpc(npc) != null))
		{
			Falar(npc, Protocol.Fala.Diz, "Agora não, estou ocupado.");
			recusa = $"{npc.Name} está ocupado agora.";
			npc = null;
		}
		if (npc == null)
		{
			Avisar(pl, recusa ?? Linguas.FraseSemNpcAoLado);
			if (arg.Length == 0) MandarEscolhas(pl, Linguas.VerboPedirAoNpc, []);   // a pagina do menu nao fica "consultando..." pra sempre
			return;
		}
		List<string> ensina = LinguasQueONpcEnsina(npc, pl);
		if (arg.Length == 0)
		{
			MandarEscolhas(pl, Linguas.VerboPedirAoNpc, ensina.Select(Linguas.Rotulo));
			if (ensina.Count == 0) Avisar(pl, string.Format(Linguas.FraseJaSabe, npc.Name));
			return;
		}
		string? lingua = ensina.Find(l => Linguas.Rotulo(l) == arg);
		if (lingua == null) { Avisar(pl, string.Format(Linguas.FraseNaoTemEssa, npc.Name)); return; }

		// UMA RECUSA POR DIA (por personagem e por lingua, a qualquer NPC): o mesmo pedido no mesmo dia nem rola o dado
		long hoje = DiaDaLinguaDeTeste ?? DiaDoMundo;
		string chave = ChaveDaRecusaDaLingua(pl.Assinatura, lingua);
		if (_recusaDaLinguaDoNpc.TryGetValue(chave, out long dia) && dia == hoje)
		{
			Falar(npc, Protocol.Fala.Diz, Sortear(Linguas.FalasDeOutroDia));
			Avisar(pl, string.Format(Linguas.NarracaoDeOutroDia, npc.Name, Linguas.NomeDe(lingua)));
			return;
		}

		// O POVO DO NPC: o planeta em que ele nasceu (o berco, a chave do Patriarca e do recrutamento); sem berco, o lugar onde ele esta
		string povo = string.IsNullOrEmpty(npc.Berco.Natal) ? npc.Zone.Name ?? "" : npc.Berco.Natal;
		double chance = Linguas.ChanceDeEnsinar(lingua, pl.Karma, ReputacaoDe(povo, pl.Conta));
		double dado = DadoDaLinguaDoNpcDeTeste ?? _rng.NextDouble();
		bool dosDeuses = lingua == Linguas.DosDeuses;
		if (dado >= chance)
		{
			_recusaDaLinguaDoNpc[chave] = hoje;
			Falar(npc, Protocol.Fala.Diz, Sortear(dosDeuses ? Linguas.FalasDaPurezaQueFalta : Linguas.FalasDaRecusa));
			Avisar(pl, string.Format(Linguas.NarracaoDaRecusa, npc.Name, Linguas.NomeDe(lingua)));
			GD.Print($"[server] lingua: {npc.Name} recusou ensinar {lingua} a {pl.Name} (chance {chance:0.##}, dado {dado:0.##}, povo {povo})");
			return;
		}

		// O SIM: a fala dele, a licao (a mesma do jogador: +10% e 2x, uma por lingua) e a narracao
		Falar(npc, Protocol.Fala.Diz, Sortear(dosDeuses ? Linguas.FalasDoEnsinoDosDeuses : Linguas.FalasDoEnsino));
		Linguas.Ensinar(pl.Ficha, lingua);
		Avisar(pl, string.Format(Linguas.NarracaoDoEnsino, npc.Name, Linguas.NomeDe(lingua)));
		if (dosDeuses) ConferirALingua(pl);   // a licao que COMPLETA a dos Deuses liga a marca do Super Shenron na hora (o pedido 306)
		MandarLinguas(pl);   // o cartao da aba Stats mostra a licao na hora
		GD.Print($"[server] lingua: {npc.Name} ensinou {lingua} a {pl.Name} (chance {chance:0.##}, dado {dado:0.##}, povo {povo})");
	}
}
