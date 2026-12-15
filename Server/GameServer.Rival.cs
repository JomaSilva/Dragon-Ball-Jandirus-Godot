using Godot;
using Jandirus.Core.Npc;
using Jandirus.Core.Stats;
using Jandirus.Core.Tech;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// (2026-12-08, pedido 320) O RIVAL DE TREINO NO MUNDO -- o habitante que a amizade cheia tornou rival (a regra pura e os numeros moram em
/// `Core/Npc/Rival.cs`, `Rivalidade`). O dono: *"transformar ele no seu rival ao qual ele acompanha seu poder (...) e essa variacao de bp n
/// deve ser instantanea podendo usar um vel*dt no lerp"*.
///
/// ============================ O REGISTRO NA FICHA, O CORPO NA MEMORIA ============================
/// O habitante comum nao sobrevive a uma sessao (o id e `_nextId++`, a semente e do povoamento), entao quem ele e mora no REGISTRO da
/// ficha do dono (`Fighter.Rival`, persistido como os aliados), e o servidor mantem UM corpo dele na casa dele (a zona e o ponto de quando
/// virou rival) ENQUANTO O DONO ESTA NO MUNDO: o relogio de 1 Hz (`TicarOsRivais`) o faz nascer quando falta e o tira quando o dono sai --
/// ou quando o registro que ele encarna nao e mais o da ficha (desfeito, a vaga reciclada). O corpo vive a rotina de habitante (nasce pelo
/// molde do cidadao, com o nome, a raca, o genero e a cara do registro), e fica FORA da amizade (`HabitanteDeAmizade`): sem presente, sem
/// recrutar, sem virar rival de outro.
///
/// ============================ O PODER ============================
/// A cada segundo, com o dono no mundo e fora de fusao, `BpAtual` anda pro alvo (`Rivalidade.Passo`: razao x o BP BASE da ficha de verdade
/// do dono) e o corpo recebe `BpAtual` (o jeito do `CravarOPoder` do Whis). Offline, nada anda: o registro fica como foi gravado.
///
/// ============================ A LUTA ============================
/// "Treinar (luta de rival)" e o treino da amizade (`PedirOTreinoDeAmizade`, o mesmo juiz), SEM a pergunta do pedido 315: ele luta com o
/// proprio poder. (2026-12-15, o pedido 387) Com pesos ele pode baixar a barra.
/// O fim que vale passa por `FimDaLutaDeRival`: o dono venceu, a razao sobe; o rival venceu, desce; o tempo, nada.
/// </summary>
public sealed partial class GameServer
{
	// =====================================================================
	// 1. ONDE OS CORPOS MORAM
	// =====================================================================
	/// <summary>Um corpo de rival no mundo: a assinatura do dono, o registro da ficha que ele encarna, e o corpo.</summary>
	private sealed class CorpoDeRival
	{
		public required string Dono;
		public required RivalDeTreino Registro;
		public required ServerPlayer Corpo;

		/// <summary>(2026-12-12, o pedido 366) A ajuda em curso: o id da presa (0 = nenhuma) e ate quando (Unix ms). So memoria.</summary>
		public int Presa;
		public long AjudaAte;

		/// <summary>(2026-12-12, o pedido 366) O id do dono no mundo, guardado pelo `DonoDoRival` (a assinatura e conferida a cada uso).</summary>
		public int DonoId;
	}

	/// <summary>Os corpos dos rivais, pelo id do corpo. SO MEMORIA: o registro mora na ficha, e o corpo se refaz a cada sessao do dono.</summary>
	private readonly Dictionary<int, CorpoDeRival> _corposDosRivais = [];

	/// <summary>O corpo do rival deste dono no mundo agora -- o do registro de AGORA da ficha dele --, se houver.</summary>
	private ServerPlayer? CorpoDoRival(ServerPlayer dono)
	{
		if (FichaDeVerdade(dono).Rival is not { } r) return null;
		foreach (CorpoDeRival c in _corposDosRivais.Values)
			if (ReferenceEquals(c.Registro, r) && _players.TryGetValue(c.Corpo.Id, out ServerPlayer? vivo) && ReferenceEquals(vivo, c.Corpo)) return c.Corpo;
		return null;
	}

	/// <summary>Este corpo e o rival deste dono?</summary>
	private bool EhORivalDe(ServerPlayer corpo, ServerPlayer dono) => ReferenceEquals(CorpoDoRival(dono), corpo);

	/// <summary>O SEU rival ao alcance da tecla E, de pe.</summary>
	private ServerPlayer? RivalDaConversa(ServerPlayer pl) =>
		CorpoDoRival(pl) is { } corpo && !corpo.Ficha.KO && !corpo.Ficha.dead && AoAlcanceDaTeclaE(pl, corpo) ? corpo : null;

	/// <summary>
	/// Quem o clique no menu do rival acha: o ao alcance, ou o corpo que o apontador mostrou, ainda dentro da folga do menu aberto (a mesma
	/// `Amizade.FolgaDoMenuAberto` do habitante: ele da um passo entre o menu abrir e o botao chegar).
	/// </summary>
	private ServerPlayer? RivalDoClique(ServerPlayer pl)
	{
		if (RivalDaConversa(pl) is { } perto) return perto;
		if (CorpoDoRival(pl) is not { } corpo || corpo.Ficha.KO || corpo.Ficha.dead) return null;
		if (!_divinoApontado.TryGetValue(pl.Id, out (ServerPlayer Quem, int Corpo, string Tipo) visto) || !ReferenceEquals(visto.Quem, pl)) return null;
		if (visto.Corpo != corpo.Id || visto.Tipo != Rivalidade.TipoDoRival) return null;
		float folga = Interacoes.Alcance + Amizade.FolgaDoMenuAberto;
		return corpo.Zone.Hash == pl.Zone.Hash && Math.Abs(corpo.Pos.X - pl.Pos.X) <= folga && Math.Abs(corpo.Pos.Y - pl.Pos.Y) <= folga ? corpo : null;
	}

	// =====================================================================
	// 2. OS VERBOS -- "Tornar rival" (o menu do amigo), a luta e o fim (o menu do rival)
	// =====================================================================
	/// <summary>
	/// "TORNAR RIVAL": as mesmas conferencias do "Recrutar" (quem pede, o habitante ao alcance, o laco cheio, ocupado), e UM rival por
	/// personagem. O MESMO corpo fica no mundo, agora como o rival (a cara, o nome e o poder de agora vao pro registro); a amizade dele sai.
	/// </summary>
	private void TornarRival(ServerPlayer pl)
	{
		if (PorQueNaoConversa(pl) is { } recusa) { Avisar(pl, recusa); return; }
		if (HabitanteDoClique(pl) is not { } npc) { Avisar(pl, "não há nenhum habitante ao seu lado."); return; }
		if (!Amizade.Cheio(LacoDe(npc, pl)))
		{
			Avisar(pl, $"{npc.Name} ainda não confia em você o bastante pra virar seu rival (amizade {LacoDe(npc, pl)?.Pontos ?? 0:0}/{Amizade.Cheia:0}).");
			return;
		}
		Fighter ficha = FichaDeVerdade(pl);
		if (ficha.Rival is { } ja) { Avisar(pl, $"você já tem um rival: {ja.Nome}. Desfaça a rivalidade com ele antes (tecla E perto dele)."); return; }
		if (TreinoDeAmizadeDe(npc) != null || PresaDoNpc(npc) != null) { Avisar(pl, $"{npc.Name} está ocupado agora."); return; }

		var r = new RivalDeTreino
		{
			Nome = npc.Name, Raca = npc.Race, Genero = npc.Genero, Visual = npc.Visual.Copiar(),
			ZonaTipo = npc.Zone.Kind, Zona = npc.Zone.Name, ZonaSeed = npc.Zone.Seed, CasaX = npc.Pos.X, CasaY = npc.Pos.Y,
			BpAtual = npc.Ficha.BP, Desde = NowMs(),
		};
		ficha.Rival = r;
		_amizades.Remove(npc.Id);
		_corposDosRivais[npc.Id] = new CorpoDeRival { Dono = pl.Assinatura, Registro = r, Corpo = npc };
		Falar(npc, Protocol.Fala.Diz, Rivalidade.FalaDoComeco);
		Avisar(pl, $"{npc.Name} agora é seu rival: ele vai treinar pra acompanhar o seu poder. Pra lutar com ele: [E] e \"{Rivalidade.RotuloTreinar}\".");
		GD.Print($"[server] rival: {pl.Name} tornou {npc.Name} ({npc.Race}, BP {npc.Ficha.BP:0}) seu rival em {npc.Zone.Name}");
		Persistir(pl);   // o rival mora na ficha: nao pode depender do proximo salvamento
		MandarAliados(pl);   // a amizade dele sai da aba
		ApontarODivinoPerto();   // o menu E aberto ainda e o do amigo ate o proximo tique do apontador
	}

	/// <summary>"TREINAR (LUTA DE RIVAL)": o treino da amizade com o SEU rival, sem a pergunta do pedido 315.</summary>
	private void TreinarComORival(ServerPlayer pl)
	{
		if (RivalDoClique(pl) is { } corpo) PedirOTreinoDeAmizade(pl, "", corpo);
		else Avisar(pl, "o seu rival não está ao seu lado.");
	}

	/// <summary>
	/// "DESFAZER A RIVALIDADE": o registro sai da ficha, e o corpo fica no mundo como um habitante comum (a amizade de voces recomeca do zero).
	/// </summary>
	private void DesfazerARivalidade(ServerPlayer pl)
	{
		if (PorQueNaoConversa(pl) is { } motivo) { Avisar(pl, motivo); return; }
		if (RivalDoClique(pl) is not { } corpo) { Avisar(pl, "o seu rival não está ao seu lado."); return; }
		Fighter ficha = FichaDeVerdade(pl);
		ficha.Rival = null;
		_corposDosRivais.Remove(corpo.Id);
		Avisar(pl, $"você desfaz a rivalidade com {corpo.Name}: ele volta à vida de antes.");
		GD.Print($"[server] rival: {pl.Name} desfez a rivalidade com {corpo.Name}");
		Persistir(pl);
		ApontarODivinoPerto();
	}

	// =====================================================================
	// 3. A LUTA DE RIVAL -- o fim que vale (chamado do `EncerrarOTreinoDeAmizade`)
	// =====================================================================
	/// <summary>
	/// O FIM DA LUTA DE RIVAL que valeu: o dono venceu (o rival chegou a metade da vida), o rival "treina pra te superar" -- a razao sobe; o
	/// rival venceu, ele "relaxa e perde um pouco" -- a razao desce; o tempo acabou, nada muda. A razao nova vai pro disco na hora.
	/// </summary>
	private void FimDaLutaDeRival(ServerPlayer dono, ServerPlayer corpo, FimDoTreinoDeAmizade fim)
	{
		if (FichaDeVerdade(dono).Rival is not { } r) return;
		if (fim == FimDoTreinoDeAmizade.Tempo)
		{
			Avisar(dono, $"a luta de rival com {corpo.Name} empatou: nada muda entre vocês.");
			return;
		}
		bool donoVenceu = fim == FimDoTreinoDeAmizade.HabitanteCedeu;
		r.Razao = Rivalidade.RazaoDepoisDaLuta(r.Razao, donoVenceu);
		if (donoVenceu) r.Vitorias++; else r.Derrotas++;
		Falar(corpo, Protocol.Fala.Diz, donoVenceu ? Rivalidade.FalaDaDerrota : Rivalidade.FalaDaVitoria);
		Avisar(dono, donoVenceu ? $"{corpo.Name} perdeu e jurou treinar pra te superar: agora ele acompanha {r.Razao:0.00}x o seu poder."
			: $"{corpo.Name} venceu e relaxou: agora ele acompanha {r.Razao:0.00}x o seu poder.");
		GD.Print($"[server] rival: a luta de {dono.Name} com {corpo.Name} acabou ({fim}) -> razao {r.Razao:0.00}");
		Persistir(dono);
	}

	// =====================================================================
	// 4. O RELOGIO -- 1 Hz (o bloco de 1 Hz do `TickDosAliados`)
	// =====================================================================
	/// <summary>
	/// A CADA SEGUNDO: (1) os corpos -- o MORTO acaba a rivalidade de vez (com aviso, como o aliado), e o corpo cujo dono saiu do mundo ou
	/// cujo registro nao e mais o da ficha sai do mundo; (2) os donos no mundo -- a casa que explodiu com o planeta acaba a rivalidade
	/// (como a morte), o poder anda um passo pro alvo (parado na fusao), o corpo que falta nasce na casa, e o corpo recebe o poder de agora.
	/// </summary>
	private void TicarOsRivais(double dt)
	{
		foreach ((int id, CorpoDeRival c) in _corposDosRivais.ToList())
		{
			ServerPlayer? dono = _players.Values.FirstOrDefault(p => EhPessoa(p) && p.Assinatura == c.Dono);
			bool doRegistro = dono != null && ReferenceEquals(FichaDeVerdade(dono).Rival, c.Registro);
			if (c.Corpo.Ficha.dead)
			{
				_corposDosRivais.Remove(id);
				if (doRegistro) AcabarARivalidadePelaMorte(dono!, c.Registro);
				continue;
			}
			bool noMundo = _players.TryGetValue(id, out ServerPlayer? vivo) && ReferenceEquals(vivo, c.Corpo);
			if (doRegistro && noMundo) continue;
			_corposDosRivais.Remove(id);   // o dono saiu do mundo, ou o registro da ficha nao e mais este
			if (noMundo) RemoverNpc(c.Corpo);
		}

		var vistos = new HashSet<string>(StringComparer.Ordinal);
		foreach (ServerPlayer pl in _players.Values.ToList())
		{
			if (!EhPessoa(pl) || FichaDeVerdade(pl).Rival is not { } r || !vistos.Add(pl.Assinatura)) continue;
			// (2026-12-08, pedido 320) a casa explodiu com o planeta (o dono fora do mundo na hora, ou o corpo tirado do mundo com ele): ele
			// morreu junto, e a rivalidade acaba como na morte -- sem isso o registro ficava na ficha sem corpo, e o dono nunca mais a desfazia
			// (2026-12-12, o pedido 366) ...menos quem SEGUE o dono: ele nao estava em casa (a bordo, com o dono), e vive -- o "Voltar pra casa"
			// e que recusa, sem casa
			bool casaPerdida = CorpoDoRival(pl) == null && ZonaMorta(new ZoneKey(r.ZonaTipo, r.Zona, r.ZonaSeed));
			if (casaPerdida && !r.Seguindo) { AcabarARivalidadePelaMorte(pl, r); continue; }
			if (!EstaFundido(pl.Id) && pl.NomeDeFusao.Length == 0)   // fundido, o BP da ficha nao e o dele: o poder espera
				r.BpAtual = Rivalidade.Passo(r.BpAtual, Rivalidade.Alvo(r.Razao, FichaDeVerdade(pl).BP), dt);
			if ((CorpoDoRival(pl) ?? NascerORival(pl, r)) is not { } corpo) continue;
			CravarOPoderDoRival(corpo, r.BpAtual);
			// (2026-12-15, o pedido 387) Esta volta de 1 Hz vem depois do juiz. Repor o limite ja com o BP novo, antes do proximo golpe.
			if (_treinosDeAmizade.TryGetValue(corpo.Id, out var treino) && treino.Alvo > 0) SegurarOPoderDoHabitante(treino);
			// (2026-12-12, o pedido 366) O ADENDO DO DONO -- "a mesma gravidade masterizada q o jogador", e "Ficar com a maior": a maestria vem
			// ANTES da viagem (o `MoveToZone` chama o `AplicarGravidade`, e ele pisa no chao pesado ja com ela), seguindo ou nao
			IgualarAGravidadeDoRival(corpo, FichaDeVerdade(pl));
			if (r.Seguindo) LevarORivalAoDono(pl, corpo);   // (o pedido 366) noutra zona, ele vai junto -- ou a bordo
		}
	}

	/// <summary>O RIVAL MORREU: a rivalidade acaba de vez -- o registro sai da ficha, e o dono sabe.</summary>
	private void AcabarARivalidadePelaMorte(ServerPlayer dono, RivalDeTreino r)
	{
		FichaDeVerdade(dono).Rival = null;
		Avisar(dono, $"{r.Nome}, o seu rival, morreu. A rivalidade de vocês acabou de vez.");
		GD.Print($"[server] rival: {r.Nome}, o rival de {dono.Name}, morreu");
		Persistir(dono);
	}

	/// <summary>
	/// O CORPO DO RIVAL NASCE NA CASA DELE: pelo molde do habitante de amizade (a rotina de habitante vem junto), com o nome, a raca, o genero
	/// e a cara do registro. O "lugar" do sorteio e o `Desde` do registro -- o mesmo corpo sorteado a cada sessao, e longe dos lugares do
	/// povoamento (um contador que comeca do zero). O ponto e o chao livre mais perto da casa (uma construcao que a cobriu depois nao
	/// prende o corpo); a casa num planeta destruido nem chega aqui (o relogio acaba a rivalidade antes).
	/// </summary>
	private ServerPlayer? NascerORival(ServerPlayer dono, RivalDeTreino r)
	{
		var zona = new ZoneKey(r.ZonaTipo, r.Zona, r.ZonaSeed);
		var casa = new Vec2(r.CasaX, r.CasaY);
		// (2026-12-12, o pedido 366) SEGUINDO, ele nasce AO LADO DO DONO -- no login, e no pouso depois de ir a bordo; onde ele nao entra
		// (`PorQueORivalNaoEntra`), nao nasce: espera a bordo
		if (r.Seguindo)
		{
			if (PorQueORivalNaoEntra(dono.Zone) != null) return null;
			zona = dono.Zone;
			casa = PontoAoLadoG11(dono);
		}
		if (NascerNpc(Amizade.MoldesRecrutaveis[0], zona, MapaDaZonaOuCatalogo(zona)?.PontoLivrePerto(casa) ?? casa, (ulong)r.Desde) is not { } corpo) return null;
		corpo.Name = corpo.Ficha.Name = r.Nome;
		corpo.Race = corpo.Ficha.Race = r.Raca;
		corpo.Genero = r.Genero;
		corpo.Visual = r.Visual.Copiar();
		_corposDosRivais[corpo.Id] = new CorpoDeRival { Dono = dono.Assinatura, Registro = r, Corpo = corpo };
		TrocarAparencias(corpo);   // o nome e a cara de quem a zona ja viu nascer
		GD.Print($"[server] rival: o corpo de {r.Nome} (rival de {dono.Name}) nasceu em {zona.Name}");
		if (r.Seguindo) Avisar(dono, $"{r.Nome} volta pro seu lado.");   // (2026-12-12, o pedido 366) o pouso, e o login
		return corpo;
	}

	// =====================================================================
	// 5. (2026-12-12, o pedido 366) O RIVAL QUE SEGUE E AJUDA -- os botoes do cartao dele na aba Allies
	// =====================================================================
	/// <summary>
	/// (2026-12-12, o pedido 366) O dono: *"permita q o npc rival (...) possa ser chamado pra te seguir (ele tb segue pra outras zonas como ir
	/// pra sala do tempo e ele ir com vc pra vcs treinarem la ou ir an sua nave pra outro planeta) podendo fica na mesma aba dos npcs companion
	/// (...) o rival tb com um cooldown alto (6h) vc pode chama-lo pra te ajudar a derrotar um npc ou player q esta no seu target"*; e o adendo,
	/// *"a mesma gravidade masterizada q o jogador"* ("Ficar com a maior").
	///
	///   * SEGUIR (`RivalDeTreino.Seguindo`, gravado): na mesma zona o `GuiarORival` (chamado do `TicarUmCorpo`) o leva atras do dono pela
	///     regra do companheiro; noutra zona o relogio de 1 Hz o poe ao lado do dono pelo `MoveToZone`, venha o dono pela porta que vier,
	///     com ate 1 s de atraso. Onde ele nao entra (`PorQueORivalNaoEntra`) ele vai A BORDO: o corpo sai do mundo, o registro continua
	///     seguindo, e o `NascerORival` o poe ao lado do dono no pouso.
	///   * AJUDAR: o alvo do dono (`AlvoId`), de pe e na zona dele, vira a presa do corpo ate o nocaute (a ajuda nao mata), a morte, a saida
	///     da zona, `Rivalidade.SegundosDaAjuda` ou a queda dele; a recarga de 6 h conta do chamado aceito e vai pro disco na hora.
	///   * A GRAVIDADE: a maestria do corpo e a MAIOR entre a dele e a do dono, posta pelo relogio e antes de cada viagem.
	/// </summary>
	private void SeguirORival(ServerPlayer pl)
	{
		if (FichaDeVerdade(pl).Rival is not { } r) { Avisar(pl, "você não tem um rival."); return; }
		r.Seguindo = true;
		Avisar(pl, $"{r.Nome} passa a seguir você.");
		GD.Print($"[server] rival: {r.Nome} passa a seguir {pl.Name}");
		Persistir(pl);   // o seguir mora no registro: o relog o guarda
		MandarAliados(pl);
	}

	/// <summary>
	/// "VOLTAR PRA CASA": ele deixa de seguir. O corpo noutra zona que nao a da casa sai do mundo, e o relogio o refaz la; a casa que explodiu
	/// com o planeta recusa (ele continua com o dono), e a luta de rival em curso tambem.
	/// </summary>
	private void MandarORivalPraCasa(ServerPlayer pl)
	{
		if (FichaDeVerdade(pl).Rival is not { } r) { Avisar(pl, "você não tem um rival."); return; }
		var casa = new ZoneKey(r.ZonaTipo, r.Zona, r.ZonaSeed);
		if (ZonaMorta(casa)) { Avisar(pl, $"{r.Nome} não tem mais casa: o planeta dele foi destruído. Ele continua com você."); return; }
		ServerPlayer? corpo = CorpoDoRival(pl);
		if (corpo != null && TreinoDeAmizadeDe(corpo) != null) { Avisar(pl, $"{r.Nome} está ocupado agora."); return; }
		r.Seguindo = false;
		if (corpo != null && corpo.Zone.Hash != casa.Hash)
		{
			_corposDosRivais.Remove(corpo.Id);
			RemoverNpc(corpo);
		}
		Avisar(pl, $"{r.Nome} volta pra casa.");
		GD.Print($"[server] rival: {r.Nome} volta pra casa ({casa.Name})");
		Persistir(pl);
		MandarAliados(pl);
	}

	/// <summary>
	/// "AJUDAR NO ALVO": as recusas, nesta ordem -- sem rival, sem alvo, o alvo e dos seus (o dono, o rival, uma criatura dele), o rival caido
	/// ou numa luta de rival, a recarga, o alvo caido ou noutra zona, a zona que ele nao entra -- e o chamado aceito: a recarga de 6 h gravada
	/// NA HORA (a recusa nao a gasta), a presa e o prazo no corpo, e o corpo vem.
	/// </summary>
	private void PedirAAjudaDoRival(ServerPlayer pl)
	{
		if (FichaDeVerdade(pl).Rival is not { } r) { Avisar(pl, "você não tem um rival."); return; }
		if (pl.AlvoId == 0 || !_players.TryGetValue(pl.AlvoId, out ServerPlayer? alvo)) { Avisar(pl, "marque um alvo primeiro (duplo clique)."); return; }
		ServerPlayer? corpo = CorpoDoRival(pl);
		// os seus: ele mesmo, o rival, e uma criatura dele (o companheiro solto)
		bool dosSeus = alvo == pl || alvo == corpo;
		if (_companheiros.TryGetValue(alvo.Id, out CompanheiroSolto? criatura) && criatura.Dono == pl.Id) dosSeus = true;
		if (dosSeus) { Avisar(pl, $"{r.Nome} não luta contra os seus."); return; }
		// CAIDO (ou morto antes do relogio) ele nao vem, e a recusa nao gasta a recarga -- senao o chamado gastava as 6 h a toa, e sem "Seguir"
		// o fim da ajuda o tirava do mundo e o relogio o refazia inteiro na casa (o chamado virava cura)
		bool caido = corpo != null && (corpo.Ficha.KO || corpo.Ficha.dead);
		if (caido || (corpo != null && TreinoDeAmizadeDe(corpo) != null)) { Avisar(pl, $"{r.Nome} está ocupado agora."); return; }
		long agora = NowMs();
		if (agora < r.AjudaProntaEm)
		{
			Avisar(pl, $"{r.Nome} só pode ajudar de novo em {Jandirus.Core.Ranks.RitualDoKaioshin.HorasEMinutos(r.AjudaProntaEm - agora)}.");
			return;
		}
		if (alvo.Ficha.dead || alvo.Ficha.KO || alvo.Zone.Hash != pl.Zone.Hash) { Avisar(pl, "o seu alvo precisa estar de pé, aqui."); return; }
		if (PorQueORivalNaoEntra(pl.Zone) != null || (corpo ??= NascerORival(pl, r)) == null) { Avisar(pl, $"{r.Nome} não pode vir até aqui."); return; }
		r.AjudaProntaEm = agora + Rivalidade.RecargaDaAjudaMs;
		Persistir(pl);   // a recarga vai pro disco na hora: relogar nao a zera
		CorpoDeRival c = _corposDosRivais[corpo!.Id];   // o `??=` acima ja o garantiu (o compilador nao segue o `||`)
		c.Presa = alvo.Id;
		c.AjudaAte = agora + Rivalidade.SegundosDaAjuda * 1000L;
		LevarORivalAoDono(pl, corpo);
		Avisar(pl, $"{r.Nome} vem te ajudar contra {NomeVisivel(alvo)}.");
		GD.Print($"[server] rival: {r.Nome} vem ajudar {pl.Name} contra {alvo.Name} (pronto de novo em 6 h)");
		MandarAliados(pl);
	}

	/// <summary>O corpo esta em servico (seguindo, ou numa ajuda)? So entao o `TicarUmCorpo` o tira da rotina de habitante.</summary>
	private static bool RivalEmServico(CorpoDeRival c) => c.Registro.Seguindo || c.Presa != 0;

	/// <summary>O dono deste corpo no mundo (a pessoa da assinatura, como no relogio), ou nulo. O id fica guardado: a 30 Hz, sem varrer.</summary>
	private ServerPlayer? DonoDoRival(CorpoDeRival c)
	{
		if (_players.TryGetValue(c.DonoId, out ServerPlayer? p) && EhPessoa(p) && p.Assinatura == c.Dono) return p;
		p = _players.Values.FirstOrDefault(x => EhPessoa(x) && x.Assinatura == c.Dono);
		c.DonoId = p?.Id ?? 0;
		return p;
	}

	/// <summary>
	/// O RAMO DO RIVAL EM SERVICO no `TicarUmCorpo` (`GameServer.Clone.cs`): a ajuda valendo da a presa; senao, seguindo e na zona do dono,
	/// a regra do companheiro (`GuiarOCompanheiro`: anda a mais de tres tiles, reaparece ao lado a mais de sessenta). Noutra zona ele espera o
	/// relogio de 1 Hz. Falso = o corpo nao pensa neste tique.
	/// </summary>
	private bool GuiarORival(ServerPlayer corpo, CorpoDeRival c, out ServerPlayer? presa, out Vec2 destino)
	{
		presa = null;
		destino = corpo.Pos;
		if (corpo.Ficha.dead) { corpo.Moving = false; return false; }   // o morto e do relogio de 1 Hz: a rivalidade acaba la
		if (corpo.Ficha.KO) { FimDaAjuda(corpo, c); corpo.Moving = false; return false; }
		if (DonoDoRival(c) is not { } dono) { corpo.Moving = false; return false; }   // o dono saiu: o relogio tira o corpo
		if (corpo.Rotina is { Afazer: not Jandirus.Core.Ai.Afazer.Ocioso } rotina) rotina.Interromper("o dono chamou");   // como o habitante com presa
		if (corpo.Ficha.train) corpo.Ficha.train = false;
		if (c.Presa != 0)
		{
			if (NowMs() < c.AjudaAte && dono.Zone.Hash == corpo.Zone.Hash && PresaDaAjuda(corpo, c.Presa) is { } m)
			{
				presa = m;
				destino = m.Pos;
				return true;
			}
			FimDaAjuda(corpo, c);
			if (!c.Registro.Seguindo) return false;   // sem seguir, o corpo saiu do mundo: o relogio o refaz na casa
		}
		if (dono.Zone.Hash != corpo.Zone.Hash) return true;   // noutra zona: o relogio de 1 Hz o leva
		const float T = ZoneCollision.TileSize;
		float d = Vec2.Distance(corpo.Pos, dono.Pos);
		if (d > Companheiros.TilesDeSumico * T) corpo.Pos = PontoAoLadoG11(dono);
		else if (d > Companheiros.TilesDeFolga * T) destino = dono.Pos;
		return true;
	}

	/// <summary>A presa da ajuda, se ainda vale: viva, de pe (a ajuda nao mata: caida, acabou) e na zona do corpo.</summary>
	private ServerPlayer? PresaDaAjuda(ServerPlayer corpo, int id)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? m) || m.Ficha.dead) return null;
		if (m.Ficha.KO) return null;   // nao letal: o alvo caido encerra a ajuda
		return m.Zone.Hash == corpo.Zone.Hash ? m : null;
	}

	/// <summary>A AJUDA ACABOU: a presa sai; sem seguir, o corpo vivo sai do mundo, e o relogio o refaz na casa.</summary>
	private void FimDaAjuda(ServerPlayer corpo, CorpoDeRival c)
	{
		if (c.Presa == 0) return;
		c.Presa = 0;
		c.AjudaAte = 0;
		if (c.Registro.Seguindo || corpo.Ficha.dead) return;
		_corposDosRivais.Remove(corpo.Id);
		RemoverNpc(corpo);
	}

	/// <summary>
	/// O CORPO VAI PRA ZONA DO DONO, ao lado dele -- o `MoveToZone` de toda viagem (a gravidade do chao novo vem junto). Na mesma zona, nada;
	/// na zona que ele nao entra, ele vai "a bordo": o corpo sai do mundo, o registro continua seguindo, e o dono sabe uma vez. A maestria A
	/// MAIOR vem ANTES do chao novo, aqui e nao so no relogio: o corpo que vem no chamado de ajuda nao espera o tique de 1 Hz esmagado.
	/// </summary>
	private void LevarORivalAoDono(ServerPlayer dono, ServerPlayer corpo)
	{
		if (corpo.Zone.Hash == dono.Zone.Hash) return;
		if (PorQueORivalNaoEntra(dono.Zone) is { } onde)
		{
			_corposDosRivais.Remove(corpo.Id);
			RemoverNpc(corpo);
			Avisar(dono, $"{corpo.Name} vai a bordo: espera você chegar a um lugar onde ele possa ficar.");
			GD.Print($"[server] rival: {corpo.Name} (rival de {dono.Name}) vai a bordo: {onde}");
			return;
		}
		IgualarAGravidadeDoRival(corpo, FichaDeVerdade(dono));
		MoveToZone(corpo.Id, dono.Zone, PontoAoLadoG11(dono));
	}

	/// <summary>
	/// Onde o rival NAO entra (nulo = entra), uma linha por lugar: o espaco (la so se anda voando), o Outro Mundo, a mente, a prisao, e os
	/// lugares fechados ao teleporte onde o dono fica preso -- o interior de um Majin e o selo da fusao (o `ZonaFechadaAoTeleporte`).
	/// </summary>
	private static string? PorQueORivalNaoEntra(ZoneKey z)
	{
		if (Espaco.EhEspaco(z)) return "o espaco";
		if (Alem.EhOAlem(z)) return "o Outro Mundo";
		if (DimensaoMental.EhAMente(z)) return "a mente";
		if (NaZonaDaPrisao(z)) return "a prisao da Patrulha";
		if (InteriorDoMajin.EhOInterior(z)) return "o interior do Majin";
		if (EhOSelo(z)) return "o selo";
		return null;
	}

	/// <summary>O CARTAO DO RIVAL na aba Allies (nulo = sem rival): o poder ESCRITO pela regra do BP, a casa, o estado e os minutos da recarga.</summary>
	private RivalNaAba? RivalNaAbaDe(ServerPlayer pl)
	{
		if (FichaDeVerdade(pl).Rival is not { } r) return null;
		ServerPlayer? corpo = CorpoDoRival(pl);
		EstadoDoRival e = EstadoDoRival.Nenhum;
		if (corpo != null) e |= EstadoDoRival.NoMundo;
		if (r.Seguindo) e |= EstadoDoRival.Seguindo;
		if (corpo != null && _corposDosRivais.TryGetValue(corpo.Id, out CorpoDeRival? c) && c.Presa != 0) e |= EstadoDoRival.Ajudando;
		if (corpo != null && corpo.Ficha.KO) e |= EstadoDoRival.Caido;
		long falta = r.AjudaProntaEm - NowMs();
		int minutos = falta <= 0 ? 0 : (int)Math.Min(ushort.MaxValue, (falta + 59_999) / 60_000);
		return new RivalNaAba(r.Nome, r.Raca, PoderEscrito(pl, r.BpAtual), NomeDoPlaneta(r.Zona), e, minutos);
	}

	/// <summary>
	/// O ADENDO DO DONO: a maestria de gravidade do corpo e a MAIOR entre a dele e a do dono ("Ficar com a maior"). Duas linhas: o lado do dono
	/// (o dono domina mais) e o lado do corpo (a casa dele e mais pesada) -- cada uma com o contra-exemplo dela na `--aliadosteste`.
	/// </summary>
	private static void IgualarAGravidadeDoRival(ServerPlayer corpo, Fighter fichaDoDono)
	{
		double doDono = fichaDoDono.GravMastered;
		if (doDono > corpo.Ficha.GravMastered) corpo.Ficha.GravMastered = doDono;
	}
	/// <summary>O CORPO RECEBE O PODER DO REGISTRO: o BP base, e a ficha refeita com ele (o `CravarOPoder` do Whis, sem o pino de chefe).</summary>
	private static void CravarOPoderDoRival(ServerPlayer corpo, double bp)
	{
		if (corpo.Ficha.BP == bp) return;
		corpo.Ficha.BP = bp;
		corpo.Ficha.Statify();
		corpo.Ficha.PowerLevel();
		corpo.SigAtributos = "";
	}
}
