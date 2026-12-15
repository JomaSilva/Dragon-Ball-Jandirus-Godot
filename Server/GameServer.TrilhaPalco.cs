using Jandirus.Core.Combat;
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// O PALCO DA `--diagtrilhabicho` (`Client/RoboDaTrilhaDoBicho.cs`, 2026-12-05, o pedido 287): o robo e um cliente no mesmo processo
/// do servidor (`--host`), e estas portas poem o bicho e o boneco no campo, ARREMESSAM pela porta de producao (`Arremessar`, a do
/// golpe que joga longe), mandam uma marca pela porta unica de decalque (`MandarDecalque`) e tiram os corpos do mundo. O que se mede
/// e a tela -- onde o rastro nasce em relacao ao corpo desenhado --, e tudo o que leva o rastro ate la e de producao.
/// </summary>
public sealed partial class GameServer
{
	/// <summary>Os corpos que este palco pos no mundo, por id -- e o que a limpeza tira.</summary>
	private readonly List<int> _corposDaTrilha = [];

	/// <summary>
	/// UM BICHO MANSO NO PONTO, pela porta de todo NPC (`NascerNpc`). Ele fica QUIETO: sai do registro da fauna, e bicho sem registro
	/// "fica parado" (`GuiarOAnimal`) -- sem pasto, sem presa e sem o tique de 1 Hz que devolve ao estoque o bicho de planeta sem fauna
	/// ou longe de gente. Um bicho andando sozinho mudaria o caminho que o robo mede. Sem especie mansa, a primeira que houver.
	/// Devolve o id e o molde da especie; id zero quando nada nasceu.
	/// </summary>
	internal (int Id, string Especie) PalcoTB_Bicho(int id, Vec2 onde)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return (0, "");
		List<MoldeDeNpc> especies = Especies();
		MoldeDeNpc? molde = especies.Find(m => !m.Animal!.Bravo) ?? especies.FirstOrDefault();
		if (molde == null || NascerNpc(molde.Id, pl.Zone, onde, ++_lugarDosAnimais) is not { } bicho) return (0, "");
		_animais.Remove(bicho.Id);
		_corposDaTrilha.Add(bicho.Id);
		return (bicho.Id, molde.Id);
	}

	/// <summary>Um corpo de bancada no ponto (o `Forjar` da `--desejoteste`: Humano, sem cliente e sem cerebro), na zona do robo.</summary>
	internal int PalcoTB_Boneco(int id, Vec2 onde)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return 0;
		int boneco = Forjar("bancada: arremessado", onde, pl.Zone, "bancada_dtrilha_boneco").Id;
		_corposDaTrilha.Add(boneco);
		return boneco;
	}

	/// <summary>
	/// ARREMESSA o corpo pela porta de producao, com a forca de referencia do Core (`Empurrao.ResistenciaPadrao`) e `tiques` tiques do
	/// DM (dois tiles cada). Devolve se ele saiu voando.
	/// </summary>
	internal bool PalcoTB_Arremessar(int alvo, Vec2 rumo, int tiques)
	{
		if (!_players.TryGetValue(alvo, out ServerPlayer? d)) return false;
		Arremessar(d, rumo, Empurrao.ResistenciaPadrao, tiques);
		return d.TiquesDeVoo > 0;
	}

	/// <summary>Uma marca no chao da zona do robo, pela porta unica de decalque -- a guarda da marca que nao e de corpo arremessado.</summary>
	internal void PalcoTB_Marca(int id, Protocol.Decal tipo, Vec2 onde, Facing dir)
	{
		if (_players.TryGetValue(id, out ServerPlayer? pl)) MandarDecalque(pl.Zone, tipo, onde, dir);
	}

	/// <summary>Poe o corpo no ponto pelo funil do teleporte de producao (`CravarPosicao`) -- o robo volta ao centro do campo.</summary>
	internal void PalcoTB_Por(int id, Vec2 onde)
	{
		if (_players.TryGetValue(id, out ServerPlayer? pl)) CravarPosicao(pl, onde);
	}

	/// <summary>Tira do mundo um corpo deste palco.</summary>
	internal void PalcoTB_Tirar(int corpo)
	{
		_corposDaTrilha.Remove(corpo);
		if (_players.TryGetValue(corpo, out ServerPlayer? c)) RemoverNpc(c);
	}

	/// <summary>Tira do mundo todo corpo que este palco pos -- a limpeza do fim do robo.</summary>
	internal void PalcoTB_TirarTodos()
	{
		foreach (int corpo in _corposDaTrilha.ToList()) PalcoTB_Tirar(corpo);
	}

	// =====================================================================
	// (2026-12-12, o pedido 367) O PALCO DA `--diagfimdecombate` -- o modo do fim do combate do `Client/RoboDeTrilha.cs`
	// =====================================================================
	/// <summary>
	/// (2026-12-12, o pedido 367) O corpo que o palco do fim do combate pos no mundo (o alvo) -- e o que o `PalcoFC_Tirar` tira. Lista de
	/// corpo, e nao de id: o alvo morto sai do `_players` no tique seguinte, e o robo ainda pergunta por ele.
	/// </summary>
	private readonly List<ServerPlayer> _corposDoFimDoCombate = [];

	/// <summary>
	/// (2026-12-12, o pedido 367) O ALVO, colado a leste do robo: um corpo da `--tiquedamorte` (`ForjarPraTique`: Humano, sem cerebro --
	/// nao revida nem anda) e FORTE (1e9 de BP, aplicado pela ficha), pra os socos da precondicao armarem a tag sem matar. Devolve o id;
	/// zero quando nada nasceu.
	/// </summary>
	internal int PalcoFC_PorOAlvo(int id)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return 0;
		ServerPlayer? alvo = ForjarPraTique(pl, "Alvo do Fim do Combate", new Vec2(20, 0), comDono: false, _corposDoFimDoCombate);
		if (alvo == null) return 0;
		PalcoFC_Poder(alvo, 1e9);
		return alvo.Id;
	}

	/// <summary>(2026-12-12, o pedido 367) O BP do corpo, aplicado pela ficha (`Statify` e `Ficha.Tick`: escrever o campo nao e aplicar).</summary>
	private void PalcoFC_Poder(ServerPlayer p, double bp)
	{
		p.Ficha.BP = bp;
		p.Ficha.Statify();
		p.Ficha.Tick(agoraMs: NowMs());
		p.Combate.SincronizarVida();
	}

	/// <summary>
	/// (2026-12-12, o pedido 367) UMA VOLTA DO `MatarNoSoco` com o ROBO de algoz: o alvo colado a leste, os dois no chao, e o soco de
	/// producao (`Atacar`) quando a recarga deixa. Devolve se o alvo esta morto.
	/// </summary>
	internal bool PalcoFC_Socar(int id, int alvo)
	{
		ServerPlayer? a = _corposDoFimDoCombate.Find(c => c.Id == alvo);
		if (a == null || !_players.TryGetValue(id, out ServerPlayer? pl)) return false;
		if (a.Ficha.dead) return true;
		pl.Facing = Facing.East;
		pl.Altitude = a.Altitude = 0;
		pl.Voando = a.Voando = false;
		if ((a.Pos - pl.Pos).LengthSquared > 24 * 24) a.Pos = pl.Pos + new Vec2(20, 0);
		if (pl.Combate.PodeAtacar()) Atacar(pl, Protocol.Golpe.Pesado);
		return a.Ficha.dead;
	}

	/// <summary>(2026-12-12, o pedido 367) O ROBO VIRA O ALGOZ (o `ArmarOAlgoz` da `--tiquedamorte`: 5e8 de BP e letal) e o alvo, 1 de BP.</summary>
	internal void PalcoFC_Enfraquecer(int id, int alvo)
	{
		if (_players.TryGetValue(id, out ServerPlayer? pl)) ArmarOAlgoz(pl);
		if (_corposDoFimDoCombate.Find(c => c.Id == alvo) is { } a) PalcoFC_Poder(a, 1);
	}

	/// <summary>
	/// (2026-12-12, o pedido 367) OUTRO corpo de pe da zona trocou golpe com o robo nos ultimos 10 s (`AtacouHaPouco`, nos dois sentidos)?
	/// Entao a regra (c) do pedido seguraria a tag DE PROPOSITO, e o robo diz SEM MEDIDA.
	/// </summary>
	internal bool PalcoFC_OutroNaTroca(int id, int alvo)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return false;
		foreach (ServerPlayer o in ZoneList(pl.Zone.Hash))
			if (o != pl && o.Id != alvo && !EhCadaver(o) && (AtacouHaPouco(o, pl) || AtacouHaPouco(pl, o))) return true;
		return false;
	}

	/// <summary>(2026-12-12, o pedido 367) A tag de combate do robo NO SERVIDOR, em segundos (o detalhe das reguas do robo); -1 sem corpo.</summary>
	internal double PalcoFC_TagNoServidor(int id) => _players.TryGetValue(id, out ServerPlayer? pl) ? pl.Combate.EmCombate : -1;

	/// <summary>
	/// (2026-12-12, o pedido 367) A LIMPEZA: o corpo que sobrou sai do mundo (`RemoverNpc`) e o cadaver do alvo, pelo funil de producao
	/// (`DesfazerOCadaver`, que avisa a zona).
	/// </summary>
	internal void PalcoFC_Tirar()
	{
		foreach (ServerPlayer c in _corposDoFimDoCombate)
		{
			if (_players.ContainsKey(c.Id)) RemoverNpc(c);
			foreach (ServerPlayer o in ZoneList(c.Zone.Hash).ToArray())
				if (o.ECadaver && o.NomeDeQuemMorreu == c.Name) DesfazerOCadaver(o);
		}
		_corposDoFimDoCombate.Clear();
	}
}
