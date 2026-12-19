using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.Races;

namespace Jandirus.Client;

public partial class CreationScreen
{
	// (2026-12-18, o pedido 430) A cor de cada canal e opcional. Nulo conserva o tom original da evolucao.
	private VBoxContainer _paginaDaEvolucao430 = null!;
	private ColorPickerButton _roxo430 = null!, _vermelho430 = null!;
	private Label _codigoRoxo430 = null!, _codigoVermelho430 = null!;
	private bool _previaDaEvolucao430, _andando430;

	private bool PodeEvoluir430() => _ficha.Race == "Demon" && _visual.Corpo == EvolucaoDemonio.CorpoInicial;

	private Control PaginaDaEvolucao430()
	{
		_paginaDaEvolucao430 = NovaPagina();
		_paginaDaEvolucao430.Alignment = BoxContainer.AlignmentMode.Center;
		var quadro = Tema.Painel1(16);
		_paginaDaEvolucao430.AddChild(quadro);
		var paleta = new VBoxContainer();
		paleta.AddThemeConstantOverride("separation", 14);
		quadro.AddChild(paleta);

		(ColorPickerButton, Label) Canal(string nome, string titulo, Action<Rgb> escolher)
		{
			var cor = new ColorPickerButton
			{
				Name = nome, EditAlpha = false, CustomMinimumSize = new Vector2(150, 36)
			};
			var linha = Linha(titulo, cor);
			linha.AddThemeConstantOverride("separation", 12);
			var codigo = new Label
			{
				CustomMinimumSize = new Vector2(86, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center
			};
			codigo.AddThemeColorOverride("font_color", Tema.Texto);
			linha.AddChild(codigo);
			paleta.AddChild(linha);
			cor.ColorChanged += tinta =>
			{
				if (!_previaDaEvolucao430 || !PodeEvoluir430()) return;
				var valor = new Rgb((byte)tinta.R8, (byte)tinta.G8, (byte)tinta.B8);
				escolher(valor);
				codigo.Text = valor.ToString();
				Previa();
			};
			return (cor, codigo);
		}

		(_roxo430, _codigoRoxo430) = Canal("Roxo430", "Partes roxas", valor => _visual.CorJanemba = valor);
		(_vermelho430, _codigoVermelho430) = Canal("Vermelho430", "Partes vermelhas", valor => _visual.CorJanemba2 = valor);
		paleta.AddChild(new HSeparator());
		var restaurar = new Button { Text = "Restaurar cores originais" };
		restaurar.Pressed += () => { RestaurarCores430(); Previa(); };
		paleta.AddChild(restaurar);
		RestaurarCores430();
		return _paginaDaEvolucao430;
	}

	private void RestaurarCores430()
	{
		static Color Cor(Rgb v) => new(v.R / 255f, v.G / 255f, v.B / 255f);
		_roxo430.Color = Cor(EvolucaoDemonio.CorPrimaria);
		_vermelho430.Color = Cor(EvolucaoDemonio.CorSecundaria);
		_codigoRoxo430.Text = EvolucaoDemonio.CorPrimaria.ToString();
		_codigoVermelho430.Text = EvolucaoDemonio.CorSecundaria.ToString();
		_visual.CorJanemba = _visual.CorJanemba2 = null;
	}
}
