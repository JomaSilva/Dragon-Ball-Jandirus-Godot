using System.Globalization;
using Jandirus.Core.Items;
using Jandirus.Core.Npc;
using Jandirus.Core.Stats;
using Jandirus.Core.Verbos;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// ============================ AS FERRAMENTAS DE TESTE DO ADMIN (2026-11-26, o pedido 257) ============================
/// O dono: *"faca todas as opcoes de debug q sao bons ao qual adms tenham pra testar tudo do jogo e editar oq quiser"*. O que nao
/// existia: ler e escrever a ficha (`/get`, `/set`, `/bp`), dar e tirar zeni e item (`/zeni`, `/giveitem`, `/removeitem`), ir a um
/// planeta pelo nome ou a um tile (`/planet`, `/pos`), o modo deus (`/god`), criar e apagar NPC (`/npc`, `/delnpc`, `/delnpcs`),
/// acertar a hora do ceu (`/settime`), levantar todos os mortos (`/reviveall`) e refazer o maior BP do servidor (`/bprecord`).
///
/// TODAS ENTRAM PELO FUNIL do `VerboDeAdmin` (`GameServer.Admin.cs`): a permissao, a linha no `admin.log` e o aviso que so os outros
/// admins leem sao os dele. O jogador chega pelo ID que o cliente manda (`ComandosDoChat.Jogador`); vazio ou 0 e quem usa
/// (`AlvoOuQuemUsa`, que ja diz ao admin quando o id nao e de ninguem).
///
/// O ALVO NAO LE NADA QUE DIGA "ADMIN": o que muda nele aparece como o jogo ja mostra (a mochila, a carteira, o lugar).
///
/// DE FORA, de proposito: os multiplicadores globais de ganho e de dano (o dono pediu pra nao trazer os verbs de variavel de
/// balanceamento do original -- ver `Client/VerbosDoJogo.cs`).
/// =======================================================================================================================
/// </summary>
public partial class GameServer
{
	/// <summary>Quantos NPCs um `/npc` cria de uma vez, no maximo.</summary>
	internal const int MaxDeNpcsPorComando = 10;

	/// <summary>Quantos itens um `/giveitem` da de uma vez, no maximo.</summary>
	internal const int MaxDeItensPorComando = 999;

	/// <summary>O teto do bolso pelo `/zeni` (o mesmo do cofre no `/set ZeniBanco`): o zeni e um `double`, e nao pode virar infinito.</summary>
	internal const double MaxDeZeniDoAdmin = 1e15;

	// O "lugar" de cada NPC de admin: a semente do corpo sai dele, e um lugar repetido daria um clone. A base alta nao bate com os
	// lugares do povoamento (1, 2, 3...), do trailer (7.700.000) nem dos animais.
	private ulong _lugarDoAdmin = 7_257_000;

	/// <summary>Os NPCs que um admin criou (por id): sao os que o `/delnpc` e o `/delnpcs` apagam.</summary>
	private readonly HashSet<int> _nascidosDoAdmin = [];

	private static bool NumeroDoAdmin(string texto, out double numero) =>
		double.TryParse(texto.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out numero) && double.IsFinite(numero);

	// =====================================================================
	// A FICHA
	// =====================================================================
	/// <summary>`admin_ver "id|campo"`: o `/get`. Vale pra qualquer corpo (um NPC marcado, pelo `alvo`).</summary>
	private void AdminVerCampo(ServerPlayer adm, string arg)
	{
		string[] p = arg.Split('|', 2);
		if (p.Length < 2 || p[1].Trim().Length == 0) { Avisar(adm, "diga o campo: /get <campo> [jogador]."); return; }
		if (AlvoOuQuemUsa(adm, p[0]) is not { } alvo) return;
		Avisar(adm, CamposDaFicha.Ler(alvo.Ficha, p[1]) is { } lido ? $"[admin] {alvo.Name}: {lido}" : $"a ficha nao tem o campo '{p[1].Trim()}'.");
	}

	/// <summary>`admin_por "id|campo|valor"`: o `/set`.</summary>
	private void AdminPorCampo(ServerPlayer adm, string arg)
	{
		string[] p = arg.Split('|', 3);
		if (p.Length < 3 || p[1].Trim().Length == 0 || p[2].Trim().Length == 0) { Avisar(adm, "diga o campo e o valor: /set <campo> <valor> [jogador]."); return; }
		if (AlvoOuQuemUsa(adm, p[0]) is { } alvo) PorNaFicha(adm, alvo, p[1], p[2]);
	}

	/// <summary>`admin_bp "id|valor"`: o `/bp`, que e o `/set BP`.</summary>
	private void AdminBp(ServerPlayer adm, string arg)
	{
		string[] p = arg.Split('|', 2);
		if (p.Length < 2 || p[1].Trim().Length == 0) { Avisar(adm, "diga o BP: /bp <valor> [jogador]."); return; }
		if (AlvoOuQuemUsa(adm, p[0]) is { } alvo) PorNaFicha(adm, alvo, nameof(Fighter.BP), p[1]);
	}

	/// <summary>
	/// A RECUSA DE ESCREVER NUM CAMPO QUE UM EFEITO QUE NAO E BUFF ESTA SEGURANDO (ou nulo). Sao os tres que somam direto na ficha ao
	/// ligar e tiram ao apagar, fora do `GameServer.Buffs.cs`: a fera (`AplicarOozaru`/`DesfazerOozaru`: os tres `T*` dela), o Ki
	/// Shield (`KiShield`: o bonus guardado no `_escudoAtivo`, somado nos dois `T*` da defesa) e as pecas de dreno vestidas
	/// (`AcertarODreno`: o `KiMod`, que e campo de base -- escrito com as pecas no corpo, saia menor que o escrito quando elas
	/// saissem; `/set KiMod 0.05` com as duas vestidas dava -0,05, e o teto de Ki negativo ia pro save).
	/// </summary>
	private string? OutroQueSegura(ServerPlayer alvo, string campo)
	{
		string? certo = CamposDaFicha.NomeDe(campo);
		return certo switch
		{
			nameof(Fighter.Tphysoff) or nameof(Fighter.Tspeed) or nameof(Fighter.Ttechnique) when alvo.Oozaru != Jandirus.Core.Forms.FormaOozaru.Nao
				=> $"{alvo.Name} esta na forma Oozaru, que mexe em {certo}: o valor escrito agora sairia torto quando ela acabar. Espere acabar.",
			nameof(Fighter.Tphysdef) or nameof(Fighter.Tkidef) when _escudoAtivo.ContainsKey(alvo.Id)
				=> $"{alvo.Name} esta com o Ki Shield aceso, que mexe em {certo}: o valor escrito agora sairia torto quando ele apagar. Espere apagar.",
			nameof(Fighter.KiMod) when alvo.Ficha.drenoVestido > 0
				=> $"{alvo.Name} veste pecas de dreno, que mexem em {certo}: o valor escrito agora sairia torto quando ele as tirar. Espere tirar.",
			_ => null,
		};
	}
	/// <summary>
	/// O FUNIL DE ESCREVER NA FICHA. Quem valida o campo e o valor e o Core (<see cref="CamposDaFicha.Por"/>); aqui fica o que so o
	/// servidor sabe: a ficha de quem esta FUNDIDO ou em outro corpo nao e a que vai pro save (recusa); a idade mora tambem no corpo
	/// (`pl.Idade`, que e de onde o save a le); e a conta vai pro disco na hora.
	///
	/// NADA E MANDADO AO CLIENTE DAQUI, de proposito: o tique das fichas (5 Hz) recalcula a ficha (`Statify`, `PowerLevel`) e manda a
	/// rapida quando o que ela mostra muda, e o tique de combate manda a lenta quando a assinatura dela muda (medido na
	/// `--ferramentasteste`: o BP de base e a idade novos chegam no tique seguinte).
	/// </summary>
	private void PorNaFicha(ServerPlayer adm, ServerPlayer alvo, string campo, string valor)
	{
		if (EstaFundido(alvo.Id) || alvo.CorpoDaPosse != null)
		{
			Avisar(adm, $"{alvo.Name} esta fundido ou em outro corpo: a ficha de agora nao e a que vai pro save. Espere ele voltar.");
			return;
		}
		// O CAMPO QUE UM BUFF ACESO ESTA SEGURANDO (uma forma, uma tecnica: `GameServer.Buffs.cs`): o apagar do buff -- e o `FichaSemOsBuffs`
		// do `Persistir` -- desfaz a soma, o fator ou o dreno em cima do que estiver escrito, e o valor posto agora sairia torto (o
		// `/set BPadd 0` de quem esta numa forma que soma ao BPadd virava BPadd negativo no save; o `/set DrainMod` de quem esta no Foco,
		// que cobra dreno -- o `DrainMod` multiplicado ao ligar e dividido ao apagar --, saia dividido pelo dreno).
		if (CamposDaFicha.NomeDe(campo) is { } certo && _buffs.TryGetValue(alvo.Id, out Dictionary<string, BuffAtivo>? acesos)
			&& acesos.Values.FirstOrDefault(b => b.Somas.ContainsKey(certo) || b.Fatores.ContainsKey(certo)
				|| (certo == nameof(Fighter.DrainMod) && b.Dreno != 1)) is { } buff)
		{
			Avisar(adm, $"{alvo.Name} esta com um buff aceso que mexe em {certo} ({buff.Nome}): o valor escrito agora sairia torto quando ele apagar. Espere apagar.");
			return;
		}
		// ...E OS TRES QUE NAO SAO BUFF e fazem a mesma conta (somam ao ligar, tiram ao apagar): a fera, o Ki Shield e as pecas de dreno
		if (OutroQueSegura(alvo, campo) is { } preso) { Avisar(adm, preso); return; }
		if (CamposDaFicha.Por(alvo.Ficha, campo, valor, out string dito, out string nome) is { } motivo) { Avisar(adm, motivo); return; }

		// a idade mora tambem no corpo (em anos inteiros), e e de la que o save a le -- (2026-12-02, o pedido 281) e passa pelo gancho de
		// quem escreve a idade (o cabelo e os avisos da velhice: `GameServer.Calendario.cs`)
		if (nome == nameof(Fighter.Idade))
		{
			int antes = alvo.Idade;
			AIdadeMudou(alvo, antes, jovemAntes: DarAIdade(alvo, (int)alvo.Ficha.Idade));
		}
		Persistir(alvo);
		Avisar(adm, $"[admin] {alvo.Name}: {dito}");
		// O MAIOR BP DO SERVIDOR so sobe (`TickFichas`), e as escalas de ganho de TODOS se medem contra ele.
		if (EhJogador(alvo) && alvo.Ficha.BP > GainKnobs.TopBP)
			Avisar(adm, $"[admin] atencao: esse BP passa do maior do servidor ({GainKnobs.TopBP:0}), que e a regua das escalas de ganho de todos e so sobe. "
						+ "Depois de baixar o BP de volta, /bprecord recalcular o refaz.");
	}

	/// <summary>`admin_topbp ""|"recalcular"`: o `/bprecord` -- o maior BP do servidor.</summary>
	private void AdminTopBp(ServerPlayer adm, string arg)
	{
		if (arg.Trim().Length == 0)
		{
			Avisar(adm, $"[admin] o maior BP do servidor (a regua das escalas de ganho): {GainKnobs.TopBP:0}. /bprecord recalcular o refaz pelos jogadores de agora.");
			return;
		}
		if (!string.Equals(arg.Trim(), "recalcular", StringComparison.OrdinalIgnoreCase)) { Avisar(adm, "uso: /bprecord, ou /bprecord recalcular."); return; }
		double antes = GainKnobs.TopBP;
		// (quem usa e um jogador: a lista nunca esta vazia. O piso de 1 e o valor com que o maior nasce.)
		GainKnobs.TopBP = Math.Max(1, Jogadores.Max(p => p.Ficha.BP));
		Avisar(adm, $"[admin] maior BP do servidor: {antes:0} -> {GainKnobs.TopBP:0}.");
	}

	// =====================================================================
	// O ZENI E A MOCHILA
	// =====================================================================
	/// <summary>
	/// `admin_zeni "id|quanto"`: soma ao bolso a parte inteira do numero (negativo tira). O bolso fica entre zero e
	/// <see cref="MaxDeZeniDoAdmin"/>. Quem manda a carteira nova ao cliente e a vigia das carteiras, no tique seguinte
	/// (`VigiarAsCarteiras`).
	/// </summary>
	private void AdminZeni(ServerPlayer adm, string arg)
	{
		string[] p = arg.Split('|', 2);
		if (p.Length < 2 || !NumeroDoAdmin(p[1], out double quanto)) { Avisar(adm, "diga quanto: /zeni <quanto> [jogador] (numero negativo tira)."); return; }
		if (AlvoOuQuemUsa(adm, p[0]) is not { } alvo || !EhPessoa(adm, alvo)) return;

		double antes = alvo.Ficha.Zeni;
		alvo.Ficha.Zeni = Math.Clamp(antes + Math.Truncate(quanto), 0, MaxDeZeniDoAdmin);
		Persistir(alvo);
		Avisar(adm, $"[admin] {alvo.Name}: {antes:0} -> {alvo.Ficha.Zeni:0} zeni.");
	}

	/// <summary>A quantidade de um `/giveitem` ou `/removeitem`: vazia e 1; senao um inteiro de 1 pra cima, com teto.</summary>
	private bool QuantosItens(ServerPlayer adm, string texto, out int quantos)
	{
		quantos = 1;
		if (texto.Trim().Length == 0) return true;
		if (!int.TryParse(texto.Trim(), out quantos) || quantos < 1) { Avisar(adm, "a quantidade e um numero inteiro, de 1 pra cima."); return false; }
		quantos = Math.Min(quantos, MaxDeItensPorComando);
		return true;
	}

	/// <summary>
	/// O FIO DOS DOIS COMANDOS DE ITEM, "id|item|quantos", em pedacos. O ITEM PODE TER '|' DENTRO (o id de item com estado: um livro de
	/// ensinamentos, um peso melhorado, uma peca vestida): o jogador e o que vem antes do PRIMEIRO '|', e a quantidade o que vem depois
	/// do ULTIMO (o chat sempre a manda; vazia = 1). Com um '|' so, o que vem depois dele e o item.
	/// </summary>
	private static string[] FioDoItem(string arg)
	{
		int a = arg.IndexOf('|'), q = arg.LastIndexOf('|');
		return a < 0 ? [arg] : q == a ? [arg[..a], arg[(a + 1)..]] : [arg[..a], arg[(a + 1)..q], arg[(q + 1)..]];
	}
	/// <summary>`admin_item_dar "id|item|quantos"`: o `/giveitem`. So o que o <see cref="ItensDoAdmin"/> deixa dar.</summary>
	private void AdminDarItem(ServerPlayer adm, string arg)
	{
		string[] p = FioDoItem(arg);
		if (p.Length < 2 || p[1].Trim().Length == 0) { Avisar(adm, "diga o item: /giveitem <item> [quantos] [jogador]."); return; }
		if (!QuantosItens(adm, p.Length > 2 ? p[2] : "", out int quantos)) return;
		if (AlvoOuQuemUsa(adm, p[0]) is not { } alvo || !EhPessoa(adm, alvo)) return;
		if (ItensDoAdmin.Achar(p[1]) is not { } item)
		{
			Avisar(adm, $"nao ha item '{p[1].Trim()}' pra dar: vale o id de um item do catalogo (as Esferas do Dragao e os itens aposentados nao se dao por aqui).");
			return;
		}

		int sobrou = alvo.Mochila.Guardar(item.Id, quantos);
		MandarMochila(alvo);
		Persistir(alvo);
		Avisar(adm, sobrou == 0
			? $"[admin] {alvo.Name} recebeu {quantos}x {item.Nome}."
			: $"[admin] {alvo.Name} recebeu {quantos - sobrou}x {item.Nome}; {sobrou} nao coube(ram) na mochila ({Inventario.Slots} espacos).");
	}

	/// <summary>`admin_item_tirar "id|item|quantos"`: o `/removeitem`. Aqui vale QUALQUER id que esteja na mochila -- e por onde sai o item estranho.</summary>
	private void AdminTirarItem(ServerPlayer adm, string arg)
	{
		string[] p = FioDoItem(arg);
		if (p.Length < 2 || p[1].Trim().Length == 0) { Avisar(adm, "diga o item: /removeitem <item> [quantos] [jogador]."); return; }
		if (!QuantosItens(adm, p.Length > 2 ? p[2] : "", out int quantos)) return;
		if (AlvoOuQuemUsa(adm, p[0]) is not { } alvo || !EhPessoa(adm, alvo)) return;

		// O ITEM EM USO NAO SAI (o scouter ligado, o peso vestido): a conta e a do `LargarItem` (`GameServer.Chao.cs`) -- sem ela o scouter
		// continuava ligado no rosto de quem ja nao o tinha. Um gemeo dele, com o mesmo id, pode sair.
		string id = p[1].Trim();
		bool emUso = CatalogoDeItens.Get(id) is { } def
					 && Saque.EmUso(def.Id, (alvo.PoderesConcedidos & Jandirus.Net.Protocol.Poder.Scouter) != 0, alvo.Ficha.Weighted > 0 ? alvo.Ficha.pesoVestido : "");
		int livres = alvo.Mochila.Quantos(id) - (emUso ? 1 : 0);
		if (emUso && livres <= 0) { Avisar(adm, $"{alvo.Name} esta usando '{id}' (ligado ou vestido): ele tem de tirar antes."); return; }
		int tirou = alvo.Mochila.Tirar(id, emUso ? Math.Min(quantos, livres) : quantos);
		if (tirou == 0) { Avisar(adm, $"{alvo.Name} nao tem '{id}' na mochila."); return; }
		MandarMochila(alvo);
		Persistir(alvo);
		Avisar(adm, $"[admin] {alvo.Name} perdeu {tirou}x {CatalogoDeItens.Get(p[1].Trim())?.Nome ?? p[1].Trim()}.");
	}

	// =====================================================================
	// OS LUGARES
	// =====================================================================
	/// <summary>
	/// `admin_planeta "id|lugar"`: o `/planet`. Leva ao ponto de nascimento de uma zona pre-feita da lista (<see cref="LugaresDoAdmin"/>),
	/// pelo nome CANONICO dela. Recusa o planeta destruido, o morto que la nao fica de pe, e quem o jogo nao deixa sair de onde esta
	/// (a Sala do Tempo, o selo, a mente, a espera do torneio, a Esfera do Dragao no bolso).
	/// </summary>
	private void AdminPlaneta(ServerPlayer adm, string arg)
	{
		string[] p = arg.Split('|', 2);
		string pedido = p.Length > 1 ? p[1] : "";
		if (LugaresDoAdmin.Achar(pedido) is not { } nome || _catalogo?.Get(nome) is not { } entrada)
		{
			Avisar(adm, (pedido.Length > 0 ? $"nao conheco o lugar '{pedido}'. " : "") + "Os lugares: " + string.Join(", ", LugaresDoAdmin.Todos) + ".");
			return;
		}
		if (AlvoOuQuemUsa(adm, p[0]) is not { } alvo || !EhPessoa(adm, alvo)) return;

		ZoneKey zona = ZoneKey.Premade(entrada.Zona);
		if (ZonaMorta(zona)) { Avisar(adm, $"{zona.Name} foi destruido: restaure o planeta antes (/restoreplanet)."); return; }
		if (MortoNaoFicaDePeEm(alvo, zona)) { Avisar(adm, $"{alvo.Name} esta morto: a alma so fica de pe no Outro Mundo (Afterlife, Heaven, Hell)."); return; }
		if (PorQueNaoSaiDaqui(alvo) is { Length: > 0 } preso) { Avisar(adm, $"{alvo.Name} nao sai de onde esta -- {preso}"); return; }

		MoveToZone(alvo.Id, zona, PontoDeNascimento(zona));
		Avisar(adm, $"[admin] {alvo.Name} foi pra {zona.Name}.");
	}

	/// <summary>
	/// `admin_tile "x y"`: o `/pos`, dentro da zona em que o admin esta. Pelo `CravarPosicao` (o caminho de "o servidor moveu voce"
	/// dentro da zona: sem tela de carregamento e sem apagar o voo). O tile que nao e chao vira o chao livre mais perto, e o admin le.
	/// </summary>
	private void AdminTile(ServerPlayer adm, string arg)
	{
		string[] p = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (p.Length != 2 || !int.TryParse(p[0], out int x) || !int.TryParse(p[1], out int y))
		{
			Avisar(adm, "diga o tile: /pos <x> <y> (dois numeros inteiros).");
			return;
		}
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(adm.Zone);
		if (mapa == null) { Avisar(adm, "aqui nao ha tiles (o espaco, ou um lugar sem mapa)."); return; }
		if (x < 0 || y < 0 || x >= mapa.Width || y >= mapa.Height) { Avisar(adm, $"o mapa daqui vai de 0,0 a {mapa.Width - 1},{mapa.Height - 1}."); return; }

		Vec2 centro = mapa.CentroDaCelula(x, y);
		Vec2 onde = mapa.PontoLivrePerto(centro);
		CravarPosicao(adm, onde);
		Avisar(adm, onde.Equals(centro)
			? $"[admin] voce esta no tile {x},{y}."
			: $"[admin] o tile {x},{y} nao e chao (parede, agua ou a borda): voce ficou no chao livre mais perto, em "
			  + $"{(int)(onde.X / ZoneCollision.TileSize)},{(int)(onde.Y / ZoneCollision.TileSize)}.");
	}

	// =====================================================================
	// O MODO DEUS
	// =====================================================================
	/// <summary>
	/// `admin_deus "id"`: liga ou desliga o modo deus (`ServerPlayer.ModoDeus`). O que ele faz mora nos funis do combate: nada fere
	/// (`CombatState.Blindado`), nao cai (`Nocautear`), a morte e negada (`NegarMorte`: so nao a de quem pula o seguro -- o `/kill` do
	/// admin, o desejo, a velhice, o preco de uma tecnica, a absorcao e a posse de quem ja estava caido), a fome e a topada nao tiram vida (`Espalhar`) e o Ki e o vigor voltam cheios a cada tique.
	///
	/// NAO LIGA em quem esta fundido ou em outro corpo: o estado de combate de agora nao e o dele. Nao vai pro save: sai com o relog.
	/// </summary>
	private void AdminDeus(ServerPlayer adm, string arg)
	{
		if (AlvoOuQuemUsa(adm, arg) is not { } alvo || !EhPessoa(adm, alvo)) return;
		if (!alvo.ModoDeus && (EstaFundido(alvo.Id) || alvo.CorpoDaPosse != null))
		{
			Avisar(adm, $"{alvo.Name} esta fundido ou em outro corpo: o modo deus espera ele voltar.");
			return;
		}
		alvo.ModoDeus = !alvo.ModoDeus;
		Avisar(adm, alvo.ModoDeus
			? $"[admin] {alvo.Name} esta no modo deus: nada o fere, ele nao cai e nao morre das mortes comuns (as de regra continuam: o /kill, um desejo, a velhice, o preco de uma tecnica), e o Ki e o vigor nao acabam. "
			  + "Nao vai pro save: sai com o relog, ou com /god de novo."
			: $"[admin] {alvo.Name} saiu do modo deus.");
		// quem ja estava caido continua caido (o modo deus so barra o PROXIMO nocaute), e ha morte de regra que so pega o caido
		if (alvo.ModoDeus && alvo.Ficha.KO) Avisar(adm, $"[admin] {alvo.Name} esta caido agora: o modo deus nao levanta ninguem (o /heal levanta).");
	}

	// =====================================================================
	// OS NPCS
	// =====================================================================
	/// <summary>
	/// O molde que o `/npc` cria: o habitante COMUM, bicho e soldado. Chefe de saga, vilao e lutador de torneio tem roteiro proprio, e o
	/// inimigo comum esta desligado no servidor (`Povoamento.PodeNascer`). O `npcs.json` chama de "cidadao" tambem quem nao e comum: as
	/// almas do Outro Mundo (nascem mortas), os personagens de nome proprio (um nome so: o Guru, o Rei Vegeta, o mestre de Yardrat) e os
	/// de nomes unicos (os Kaioshin, que o cargo de um jogador tira do mundo) -- uma copia deles confundiria o sistema de cada um.
	/// </summary>
	private static bool MoldeDoAdmin(MoldeDeNpc molde) => molde.Tipo switch
	{
		TipoDeNpc.Animal or TipoDeNpc.Soldado => true,
		TipoDeNpc.Cidadao => !molde.Alma && !molde.NomesUnicos && molde.Nomes.Length != 1,
		_ => false,
	};

	/// <summary>
	/// `admin_npc "molde|quantos"`: o `/npc`. Sem molde, lista os que ha (no chat, e pro cliente completar -- o cliente nao le o
	/// `npcs.json`). Com ele, cria ate <see cref="MaxDeNpcsPorComando"/> ao lado de quem usa, cada um com o seu "lugar" (a semente do
	/// corpo), respeitando os tetos do povoamento (`CabeMaisUmCorpo`).
	/// </summary>
	private void AdminNpc(ServerPlayer adm, string arg)
	{
		string[] p = arg.Split('|', 2);
		string id = p[0].Trim();
		List<MoldeDeNpc> moldes = [.. (_moldes?.Todos ?? []).Where(MoldeDoAdmin).OrderBy(m => m.Id, StringComparer.OrdinalIgnoreCase)];
		if (id.Length == 0)
		{
			Avisar(adm, $"[admin] moldes que o /npc cria ({moldes.Count}): " + string.Join(", ", moldes.Select(m => m.Id)) + ".");
			MandarEscolhas(adm, "admin_npc", moldes.Select(m => $"{m.Id}|{m.Nome}"));
			return;
		}
		if (moldes.Find(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase)) is not { } molde)
		{
			Avisar(adm, _moldes?.Get(id) == null
				? $"nao ha molde '{id}'. /npc sem nada lista os que ha."
				: $"o molde '{id}' nao nasce por aqui: so habitante comum, bicho e soldado (alma, personagem de nome proprio, chefe, vilao e lutador de torneio tem roteiro proprio).");
			return;
		}
		// O BICHO SO VIVE ONDE HA FAUNA: fora dela o tique dos animais o tira do mundo no segundo seguinte (`GameServer.Animais.cs`)
		if (molde.Tipo == TipoDeNpc.Animal && !RecebeFauna(adm.Zone))
		{
			Avisar(adm, $"aqui nao ha fauna: o bicho '{molde.Id}' sumiria no segundo seguinte. Crie-o num planeta com bichos.");
			return;
		}
		// O HABITANTE QUE TIRA A RACA DO BERCO DO LUGAR (o molde que nao declara as dele: o `cidadao`) so nasce onde alguma raca tem
		// berco. Onde nenhuma tem (o espaco, uma estacao, Arconia) o `SorteioDeNpc.Sortear` estoura de proposito -- e este comando morria
		// calado, sem resposta (medido na `--ferramentasteste`, 2026-11-26: "nenhuma raca tem berco em 'Espaco'"). O bicho nao pede raca.
		if (molde.Tipo != TipoDeNpc.Animal && _racas != null && SorteioDeNpc.RacasPossiveis(molde, adm.Zone.Name, _racas).Length == 0)
		{
			Avisar(adm, $"aqui nao nasce '{molde.Id}': nenhuma raca tem berco neste lugar, e o molde nao traz as dele. Crie-o num planeta habitado.");
			return;
		}
		int quantos = 1;
		if (p.Length > 1 && p[1].Trim().Length > 0 && (!int.TryParse(p[1].Trim(), out quantos) || quantos < 1))
		{
			Avisar(adm, "a quantidade e um numero inteiro, de 1 pra cima.");
			return;
		}
		quantos = Math.Min(quantos, MaxDeNpcsPorComando);

		ZoneCollision? mapa = MapaDaZonaOuCatalogo(adm.Zone);
		int nasceram = 0;
		string parou = "";
		for (int i = 0; i < quantos; i++)
		{
			if (!CabeMaisUmCorpo(adm.Zone, Povoamento.MaxPorZona, Povoamento.MaxNoServidor, out string porque)) { parou = porque; break; }
			// em fileiras de cinco, a dois tiles de quem usa (junto de parede o chao livre mais perto pode ser o mesmo pra dois deles)
			Vec2 desejado = adm.Pos + new Vec2(ZoneCollision.TileSize * (2 + i % 5), ZoneCollision.TileSize * (i / 5));
			if (NascerNpc(molde.Id, adm.Zone, mapa?.PontoLivrePerto(desejado) ?? desejado, ++_lugarDoAdmin) is not { } npc)
			{
				parou = "o molde nao pode nascer agora (o console do servidor diz por que).";
				break;
			}
			_nascidosDoAdmin.Add(npc.Id);
			nasceram++;
		}
		Avisar(adm, $"[admin] {nasceram}x {molde.Nome} ({molde.Id}) ao seu lado." + (parou.Length > 0 ? $" Parei ai: {parou}" : ""));
	}

	/// <summary>
	/// `admin_npc_apagar "id"`: o `/delnpc`. So o NPC que um admin criou (o `/npc`): o resto do mundo tem dono -- o roteiro de uma
	/// saga, o plano de povoamento, um jogador de quem e companheiro -- e sai pelo caminho de sempre (o `/kill`).
	/// </summary>
	private void AdminApagarNpc(ServerPlayer adm, string arg)
	{
		if (AlvoOuQuemUsa(adm, arg) is not { } npc) return;
		if (!EhNpcDoMundo(npc)) { Avisar(adm, "marque um NPC antes (duplo clique nele) e use /delnpc alvo -- jogador nao se apaga."); return; }
		if (!_nascidosDoAdmin.Remove(npc.Id))
		{
			Avisar(adm, $"{npc.Name} nao foi criado por um admin (o /npc): esse sai pelo caminho de sempre (/kill alvo).");
			return;
		}
		string nome = npc.Name;
		RemoverNpc(npc);
		Avisar(adm, $"[admin] {nome} foi apagado.");
	}

	/// <summary>`admin_npcs_apagar`: o `/delnpcs` -- todos os que um admin criou e que ainda estao no mundo.</summary>
	private void AdminApagarNpcs(ServerPlayer adm)
	{
		int apagados = 0;
		foreach (int id in _nascidosDoAdmin.ToList())
			if (_players.TryGetValue(id, out ServerPlayer? npc)) { RemoverNpc(npc); apagados++; }
		_nascidosDoAdmin.Clear();
		Avisar(adm, $"[admin] {apagados} NPC(s) de admin apagado(s).");
	}

	// =====================================================================
	// A HORA E OS MORTOS
	// =====================================================================
	/// <summary>
	/// `admin_hora "h"`: o `/settime`. Adianta o ceu ate a hora dada (0 a 24) do planeta em que o admin esta -- SO PRA FRENTE, como o
	/// meio-dia e a lua cheia (`GameServer.Ceu.cs`): o adianto e acumulado, e o relogio do mundo (o calendario, os prazos) nunca anda
	/// pra tras. Quem manda o ceu novo a todos e a sincronia do tique do ceu, no segundo seguinte.
	/// </summary>
	private void AdminHora(ServerPlayer adm, string arg)
	{
		if (!NumeroDoAdmin(arg, out double hora) || hora < 0 || hora > 24) { Avisar(adm, "diga a hora, de 0 a 24: /settime 18."); return; }
		RelogioDoPlaneta relogio = RelogioDoLugar(adm);
		double dia = relogio.DiaLocal(TempoDoMundo);
		double alvo = Math.Floor(dia) + hora / 24;
		if (alvo <= dia) alvo += 1;
		_adiantoDoCeu += (alvo - dia) * relogio.SegundosPorDia;

		EstadoDoCeu fim = CeuDe(adm);
		Avisar(adm, $"[admin] ceu adiantado pras {hora:0.#}h deste planeta: {(fim.Noite ? "noite" : "dia")} (hora {fim.Hora * 24:0.0}). "
					+ "O relogio do mundo andou junto, ate um dia pra frente.");
	}

	/// <summary>`admin_reviver_todos`: o `/reviveall` -- cada jogador morto, pelo mesmo caminho do `/revive`.</summary>
	private void AdminReviverTodos(ServerPlayer adm)
	{
		int n = 0;
		foreach (ServerPlayer p in Jogadores.ToList())
		{
			if (!p.Ficha.dead) continue;
			Restaurar(p, reviver: true);
			if (p != adm) Avisar(p, "voce volta a si.");
			n++;
		}
		Avisar(adm, $"[admin] {n} morto(s) de pe.");
	}
}
