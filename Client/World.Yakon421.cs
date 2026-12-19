using Godot;

namespace Jandirus.Client;

// (2026-12-17, o pedido 421) A mesma dupla conserva a boca e a origem da luz entre o aviso e a resposta do servidor.
public partial class World
{
	private bool EfeitoDoYakon421(string efeito, long ms)
	{
		if (!efeito.StartsWith("yakon421:", StringComparison.Ordinal)) return false;
		string[] dados = efeito.Split(':');
		if (dados.Length != 4 || dados[1] is not ("aviso" or "dreno" or "excesso" or "explosao")
			|| !int.TryParse(dados[2], out int yakon) || !int.TryParse(dados[3], out int alvo)
			|| yakon == 0 || alvo == 0 || yakon == alvo) return true;

		string nome = $"Sucao421_{_zonaDoAtual.Hash}_{yakon}_{alvo}";
		var no = _atores.GetNodeOrNull<SucaoDoYakon421>(nome);
		if (ms <= 0)
		{
			if (no?.Fase == dados[1]) no.QueueFree();
			return true;
		}
		if (no == null || no.IsQueuedForDeletion())
		{
			no = new SucaoDoYakon421 { Name = nome };
			_atores.AddChild(no);
		}
		no.Iniciar(this, _zonaDoAtual.Hash, yakon, alvo, dados[1], ms);
		return true;
	}

	internal Vector2? BocaDoYakon421(int id) =>
		PosicaoDesenhadaDe(id) is { } corpo && VisualDe(id) is { } visual ? corpo + visual.BocaDoYakon421 : null;

	internal bool MesmaZonaDoYakon421(ulong zona) => zona == _zonaDoAtual.Hash;

	// (2026-12-17, o pedido 421) A bancada espera o desenho do efeito e, na sobrecarga, o proprio clarao.
	internal bool DrenoVisivel421(string fase)
	{
		foreach (Node n in _atores.GetChildren())
			if (n is SucaoDoYakon421 s && s.Fase == fase && s.Desenhado && s.IsVisibleInTree() && !s.IsQueuedForDeletion()) return true;
		return false;
	}
}
