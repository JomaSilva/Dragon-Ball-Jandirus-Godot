#if DEBUG
using Godot;

namespace Jandirus.Client;

public partial class MenuJogo
{
	// (2026-12-16, o pedido 417) Sem inventar tecnicas nem mudar o arquivo de preferencias. Usa os botoes que o personagem ja pode acionar.
	private async System.Threading.Tasks.Task FotosTeclas417(GameClient cli, Func<string, System.Threading.Tasks.Task> foto)
	{
		if (!cli.Connected || TelaDeTeclas.Instancia is not { } tela) throw new InvalidOperationException("Tela de teclas indisponivel.");
		static IEnumerable<Node> Filhos(Node raiz)
		{
			foreach (Node n in raiz.GetChildren())
			{
				yield return n;
				foreach (var outro in Filhos(n)) yield return outro;
			}
		}
		var rolagem = Filhos(tela).OfType<ScrollContainer>().First();
		var busca = Filhos(tela).OfType<LineEdit>().First();
		string anterior = busca.Text;
		int posicao = rolagem.ScrollVertical;
		await Teclas.ComTeclasDeTesteDoGuia(async () =>
		{
			try
			{
				var acoes = new[] { Verbos.Skills, Verbos.Aprendizado, Verbos.Outros }
					.SelectMany(cat => Verbos.Da(cat).Where(Verbos.Visivel).Where(v => v.Acionar != null && v.PodeAgora)
						.OrderBy(v => v.Nome.Length > 12).ThenBy(v => v.Nome.Length))
					.DistinctBy(v => v.ChaveOuNome).Take(6).ToArray();
				if (acoes.Length == 0) throw new InvalidOperationException("Nenhuma acao disponivel para a barra.");
				Key[] teclas = [Key.Key1, Key.Key2, Key.Key3, Key.Key4, Key.Key5, Key.Key6];
				string primeira = "";
				for (int i = 0; i < acoes.Length; i++)
				{
					var a = new Atalho("verbo", acoes[i].ChaveOuNome, acoes[i].Nome);
					Key k = Teclas.Combinar417(new InputEventKey { PhysicalKeycode = teclas[i], CtrlPressed = i < 3, ShiftPressed = i == 0 || i >= 3 });
					if (i == 0) primeira = Teclas.Nome(k);
					Teclas.Ligar(k, a);
					Teclas.Fixar417(i + 1, a);
				}
				busca.Text = "";
				tela.Abrir();
				await ToSignal(GetTree().CreateTimer(.25), SceneTreeTimer.SignalName.Timeout);
				var alvo = Filhos(rolagem).OfType<Button>().First(b => b.Text == primeira);
				rolagem.ScrollVertical += (int)(alvo.GlobalPosition.Y - rolagem.GlobalPosition.Y) - 44;
				await foto("teclas-combinadas");
				var area = rolagem.GetGlobalRect();
				if (area.Position.X < 0 || area.End.X > GetViewport().GetVisibleRect().Size.X)
					throw new InvalidOperationException("BAR417.6 a lista de teclas saiu da tela");
				tela.Fechar();
				await ToSignal(GetTree().CreateTimer(.25), SceneTreeTimer.SignalName.Timeout);
				await foto("barra-de-acoes");
			}
			finally
			{
				tela.Fechar();
				busca.Text = anterior;
				rolagem.ScrollVertical = posicao;
			}
		});
	}
}
#endif
