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
