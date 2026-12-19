#if DEBUG
using Godot;
using Servidor = Jandirus.Server.GameServer;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

public partial class MenuJogo
{
	// (2026-12-16, o pedido 417) Confere cada corpo na arvore do cliente antes de fotografar. As legendas usam a camada da partida.
	private async Tarefa FotosCidade417(GameClient cli, Func<string, Tarefa> foto)
	{
		if (Servidor.Instance is not { } srv || World.Instancia is not { } mundo)
			throw new InvalidOperationException("Palco da cidade indisponivel");
		var arvore = GetTree();
		bool Pronto(int id)
		{
			if (mundo.FindChild($"Remoto{id}", true, false) is not RemotePlayer r) return false;
			var visual = r.GetNodeOrNull<CharacterVisual>("Visual");
			return visual?.FolhaDoCorpoDeTeste is { Length: > 0 } && visual.IsVisibleInTree();
		}
		foreach (bool eco in new[] { false, true })
		{
			string nome = eco ? "eco-divino" : "cidade-servicos";
			var anterior = cli.Aparencia412;
			var (ids, cena, voltar) = srv.FotoDaCidade417(cli.LocalId, eco);
			void Mostrar() => cli.Aparencia412 = cena;
			try
			{
				ulong limite = Time.GetTicksMsec() + 4_000;
				while (!ids.All(Pronto) && Time.GetTicksMsec() < limite)
					await ToSignal(arvore.CreateTimer(.08), SceneTreeTimer.SignalName.Timeout);
				if (!ids.All(Pronto)) throw new InvalidOperationException("NPC sem visual em " + nome);
				arvore.ProcessFrame += Mostrar;
				Mostrar();
				await ToSignal(arvore.CreateTimer(.35), SceneTreeTimer.SignalName.Timeout);
				await foto(nome);
			}
			finally
			{
				arvore.ProcessFrame -= Mostrar;
				cli.Aparencia412 = anterior;
				voltar();
			}
			await ToSignal(arvore.CreateTimer(.2), SceneTreeTimer.SignalName.Timeout);
		}
	}
}
#endif
