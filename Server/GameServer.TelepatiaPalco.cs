using Godot;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// O PALCO DO ROBO `--diagtelepatia` (2026-12-07, o pedido 312). O dono: "Telepathy e outras skills como na imagem n estao funcionando
/// como deveriam". O robo e o servidor rodam no mesmo processo (`--host`); quem decide continua sendo o verbo de producao (o clique da
/// janela volta pelo `C2S.Habilidade`). O palco so monta a cena: as skills que abrem a janela de escolha, o Ki cheio e o OUVINTE -- um
/// corpo forjado a 3 tiles que conta como mente (`MentesDoPalcoDeTeste`) e cujas entregas o robo le (`EscutaDeEntregas`).
/// </summary>
public partial class GameServer
{
	/// <summary>As skills que o palco da: Telepathy, Expand_Body, Magic_Words, Observe e Restore_Youth.</summary>
	private static readonly string[] PathsDoPalcoTele =
	[
		"/datum/skill/Telepathy", "/datum/skill/expand", "/datum/skill/Magic_Unleashed", "/datum/skill/general/observe",
		"/datum/skill/rank/Restore_Youth",
	];

	private ServerPlayer? _ouvinteDoPalcoTele;

	/// <summary>
	/// A cena: quem joga ganha as cinco skills (o livro e o pacote, que e o que faz o botao nascer no cliente) e o Ki cheio; o Ouvinte
	/// nasce a 3 tiles, na zona de quem joga, e entra na `MentesDoPalcoDeTeste`. A escuta das entregas liga aqui e desliga no `Limpar`.
	/// </summary>
	internal bool PalcoTele_Montar(int id)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? eu)) return false;
		eu.Livro ??= new Jandirus.Core.Skills.SkillBook();
		// (2026-12-08, o pedido 312) o Restore_Youth e skill de CARGO: dada pelo `Dar`, a reconciliacao de 1 Hz (`ReconciliarDadiva`) a
		// tirava de quem nao tem o trono antes do clique do robo, e o botao sumia. A copia ENSINADA de skill de cargo que nunca se
		// ensinou fica (`DadivaDeCargo.Revogavel`).
		foreach (string path in PathsDoPalcoTele)
			if (!eu.Livro.Sabe(path))
			{
				if (path.StartsWith("/datum/skill/rank/", System.StringComparison.Ordinal)) eu.Livro.DarComoEnsinada(path);
				else eu.Livro.Dar(path);
			}
		MandarSkills(eu, forcar: true);
		eu.Ficha.Ki = eu.Ficha.MaxKi;

		ServerPlayer ouvinte = ForjarComSkills("Ouvinte", eu.Pos + new Vec2(3 * ZoneCollision.TileSize, 0), 5_000);
		ouvinte.Conta = "palco_tele_ouvinte";
		// (a forja poe o corpo na Terra; o Ouvinte vai pra zona de quem joga, seja qual for)
		if (!ouvinte.Zone.Equals(eu.Zone))
		{
			ZoneList(ouvinte.Zone.Hash).Remove(ouvinte);
			ouvinte.Zone = eu.Zone;
			ZoneList(eu.Zone.Hash).Add(ouvinte);
		}
		TrocarAparencias(ouvinte);
		_ouvinteDoPalcoTele = ouvinte;
		MentesDoPalcoDeTeste = [ouvinte.Id];
		EscutaDeEntregas = [];
		GD.Print($"[telepatia] palco: {eu.Name} com as cinco skills, o Ouvinte a 3 tiles (id {ouvinte.Id})");
		return true;
	}

	/// <summary>O id do Ouvinte (0 = nao ha).</summary>
	internal int PalcoTele_Ouvinte() => _ouvinteDoPalcoTele?.Id ?? 0;

	// (2026-12-16, o pedido 403) O tique libera a skill. A janela e a troca de corpo usam a rede de verdade.
	internal System.Action PalcoTele_Demonio(int id)
	{
		var p = _players[id];
		var f = p.Ficha;
		var antes = (p.Race, f.Race, f.ParentRace, p.Visual, f.BP, f.demon_can_evolve, f.demon_evolved);
		p.Race = f.Race = f.ParentRace = "Demon";
		p.Visual = new() { Corpo = 3, Cabelo = "Bald" };
		f.BP = 1_000_000;
		f.demon_can_evolve = f.demon_evolved = false;
		AplicarForma(p);
		ReapresentarAparencia(p);
		return () =>
		{
			(p.Race, f.Race, f.ParentRace, p.Visual, f.BP, f.demon_can_evolve, f.demon_evolved) = antes;
			p.CorpoDemonioAConfirmar = p.CorpoAoEvoluir = 0;
			p.CenaSegundos = p.FormaSegundos = 0;
			AplicarForma(p);
			ReapresentarAparencia(p);
			Persistir(p);
		};
	}

	// (2026-12-16, o pedido 406) A bancada so arma a skill e acha espaco. O pacote do cliente e que deve fazer o salto.
	internal (Vec2 De, Vec2 Destino, System.Action Devolver) PalcoTele_Piscar(int id)
	{
		ServerPlayer p = _players[id];
		var f = p.Ficha;
		Vec2 de = p.Pos;
		Vec2 destino = de;
		var mapa = MapaDoSalto(p.Zone);
		int alcance = Math.Min(2, ZanzorangeG10(f));
		for (int n = alcance; n > 0 && destino.Equals(de); n--)
		foreach (Vec2 lado in new[] { new Vec2(-1, 0), new Vec2(1, 0), new Vec2(0, -1), new Vec2(0, 1) })
		{
			Vec2 perto = de + lado * (n * ZoneCollision.TileSize);
			if (mapa != null && (MoveRules.Occupied(mapa, perto) || MoveRules.PathOccupied(mapa, de, perto))) continue;
			destino = perto;
			break;
		}
		bool sabia = p.Livro.Sabe(PathDoZanzoken);
		if (!sabia) p.Livro.Dar(PathDoZanzoken);
		var antes = (f.Ki, f.zanzoDesligado, p.Visual.Corpo, p.AlvoId);
		p.AlvoId = 0;
		f.Ki = f.MaxKi;
		f.zanzoDesligado = false;
		MandarSkills(p, forcar: true);
		var ouvinte = _ouvinteDoPalcoTele;
		Vec2 onde = ouvinte?.Pos ?? de;
		if (ouvinte != null) CravarPosicao(ouvinte, de + new Vec2(0, 8 * ZoneCollision.TileSize));
		return (de, destino, () =>
		{
			if (!sabia) p.Livro.Esquecer(PathDoZanzoken);
			(f.Ki, f.zanzoDesligado, p.Visual.Corpo, p.AlvoId) = antes;
			if (ouvinte != null) CravarPosicao(ouvinte, onde);
			CravarPosicao(p, de);
			ReapresentarAparencia(p);
			MandarSkills(p, forcar: true);
		});
	}

	internal bool PalcoTele_Chegou(int id, Vec2 destino) =>
		_players.TryGetValue(id, out var p) && Vec2.Distance(p.Pos, destino) < 1 && p.Visual.Corpo == 111;

	internal void PalcoTele_Folha(int id, int indice)
	{
		ServerPlayer p = _players[id];
		p.Visual.Corpo = indice;
		ReapresentarAparencia(p);
	}

	/// <summary>Chegou ao Ouvinte alguma entrega com este trecho? (a telepatia chega como aviso: `Mandar` -> `EscutaDeEntregas`)</summary>
	internal bool PalcoTele_OuvinteOuviu(string trecho) =>
		_ouvinteDoPalcoTele is { } o
		&& EscutaDeEntregas?.Exists(e => e.Para == o.Id && e.Texto.Contains(trecho, StringComparison.OrdinalIgnoreCase)) == true;

	/// <summary>Quem joga marca o Ouvinte, e o Ouvinte fica COLADO nele (o `Restore_Youth` e de quem esta a 1 tile, `TilesDaJuventudeG8`).</summary>
	internal bool PalcoTele_Marcar(int id)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? eu) || _ouvinteDoPalcoTele is not { } o || !_players.ContainsKey(o.Id)) return false;
		CravarPosicao(o, eu.Pos + new Vec2(ZoneCollision.TileSize * 0.9f, 0));
		eu.AlvoId = o.Id;
		return true;
	}

	/// <summary>Esquece as cinco skills, tira o Ouvinte do mundo e desliga as duas escutas do palco.</summary>
	internal void PalcoTele_Limpar(int id)
	{
		if (_players.TryGetValue(id, out ServerPlayer? eu) && eu.Livro != null)
		{
			foreach (string path in PathsDoPalcoTele)
				if (eu.Livro.Sabe(path)) eu.Livro.Esquecer(path);
			eu.AlvoId = 0;
		}
		if (_ouvinteDoPalcoTele is { } o && _players.ContainsKey(o.Id)) DespedirCorpo(o);
		_ouvinteDoPalcoTele = null;
		MentesDoPalcoDeTeste = null;
		EscutaDeEntregas = null;
	}
}
