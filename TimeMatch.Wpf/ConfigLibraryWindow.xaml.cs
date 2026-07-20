using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using TimeMatch.Wpf.Models;
using TimeMatch.Wpf.Services;

namespace TimeMatch.Wpf;

public partial class ConfigLibraryWindow : Window
{
    private readonly CategoryLibrary _library;

    public ConfigLibraryWindow()
    {
        InitializeComponent();
        _library = CategoryLibraryManager.Load();

        L1RulesListBox.ItemsSource = new ObservableCollection<L1Rule>(_library.L1Rules);
        L2CategoriesListBox.ItemsSource = new ObservableCollection<L2Category>(_library.L2Categories);
    }

    private void OnL1RuleSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (L1RulesListBox.SelectedItem is L1Rule selected)
        {
            L1NameTextBox.Text = selected.Name;
            L1KeywordsTextBox.Text = string.Join(", ", selected.Keywords);
            L1EffectPromptTextBox.Text = selected.EffectPrompt;
        }
        else
        {
            L1NameTextBox.Clear();
            L1KeywordsTextBox.Clear();
            L1EffectPromptTextBox.Clear();
        }
    }

    private void OnL2CategorySelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (L2CategoriesListBox.SelectedItem is L2Category selected)
        {
            L2NameTextBox.Text = selected.Name;
            L2PhrasesTextBox.Text = string.Join("\n", selected.PromptPhrases);
            L2EffectPromptTextBox.Text = selected.EffectPrompt;
        }
        else
        {
            L2NameTextBox.Clear();
            L2PhrasesTextBox.Clear();
            L2EffectPromptTextBox.Clear();
        }
    }

    private void OnAddL1RuleClick(object sender, RoutedEventArgs e)
    {
        var name = L1NameTextBox.Text.Trim();
        var keywordsText = L1KeywordsTextBox.Text.Trim();
        var effectPrompt = L1EffectPromptTextBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show("请输入规则名称", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var keywords = ParseKeywords(keywordsText);
        if (keywords.Count == 0)
        {
            MessageBox.Show("请输入至少一个关键词", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (IsNameDuplicate(name, null, true))
        {
            MessageBox.Show($"分类名称 \"{name}\" 已存在，请修改现有条目或更换名称", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var collection = (ObservableCollection<L1Rule>)L1RulesListBox.ItemsSource;
        collection.Add(new L1Rule { Name = name, Keywords = keywords, EffectPrompt = effectPrompt });

        ClearL1Inputs();
    }

    private void OnEditL1RuleClick(object sender, RoutedEventArgs e)
    {
        if (L1RulesListBox.SelectedItem is not L1Rule selected)
        {
            MessageBox.Show("请先选择要修改的 L1 规则", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var name = L1NameTextBox.Text.Trim();
        var keywordsText = L1KeywordsTextBox.Text.Trim();
        var effectPrompt = L1EffectPromptTextBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show("请输入规则名称", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var keywords = ParseKeywords(keywordsText);
        if (keywords.Count == 0)
        {
            MessageBox.Show("请输入至少一个关键词", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (IsNameDuplicate(name, selected.Name, true))
        {
            MessageBox.Show($"分类名称 \"{name}\" 已存在，请修改现有条目或更换名称", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        selected.Name = name;
        selected.Keywords = keywords;
        selected.EffectPrompt = effectPrompt;

        RefreshL1Collection(selected);
        ClearL1Inputs();
    }

    private void OnDeleteL1RuleClick(object sender, RoutedEventArgs e)
    {
        if (L1RulesListBox.SelectedItem is L1Rule selected)
        {
            var collection = (ObservableCollection<L1Rule>)L1RulesListBox.ItemsSource;
            collection.Remove(selected);
            ClearL1Inputs();
        }
    }

    private void OnAddL2CategoryClick(object sender, RoutedEventArgs e)
    {
        var name = L2NameTextBox.Text.Trim();
        var phrasesText = L2PhrasesTextBox.Text.Trim();
        var effectPrompt = L2EffectPromptTextBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show("请输入类型名称", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (IsNameDuplicate(name, null, false))
        {
            MessageBox.Show($"分类名称 \"{name}\" 已存在，请修改现有条目或更换名称", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var phrases = ParsePhrases(phrasesText);
        var collection = (ObservableCollection<L2Category>)L2CategoriesListBox.ItemsSource;
        collection.Add(new L2Category { Name = name, PromptPhrases = phrases, EffectPrompt = effectPrompt });

        ClearL2Inputs();
    }

    private void OnEditL2CategoryClick(object sender, RoutedEventArgs e)
    {
        if (L2CategoriesListBox.SelectedItem is not L2Category selected)
        {
            MessageBox.Show("请先选择要修改的 L2 类型", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var name = L2NameTextBox.Text.Trim();
        var phrasesText = L2PhrasesTextBox.Text.Trim();
        var effectPrompt = L2EffectPromptTextBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show("请输入类型名称", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (IsNameDuplicate(name, selected.Name, false))
        {
            MessageBox.Show($"分类名称 \"{name}\" 已存在，请修改现有条目或更换名称", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        selected.Name = name;
        selected.PromptPhrases = ParsePhrases(phrasesText);
        selected.EffectPrompt = effectPrompt;

        RefreshL2Collection(selected);
        ClearL2Inputs();
    }

    private void OnDeleteL2CategoryClick(object sender, RoutedEventArgs e)
    {
        if (L2CategoriesListBox.SelectedItem is L2Category selected)
        {
            var collection = (ObservableCollection<L2Category>)L2CategoriesListBox.ItemsSource;
            collection.Remove(selected);
            ClearL2Inputs();
        }
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        var l1Rules = ((ObservableCollection<L1Rule>)L1RulesListBox.ItemsSource).ToList();
        var l2Categories = ((ObservableCollection<L2Category>)L2CategoriesListBox.ItemsSource).ToList();

        _library.L1Rules = l1Rules;
        _library.L2Categories = l2Categories;
        CategoryLibraryManager.Save(_library);

        MessageBox.Show("配置库已保存", "成功", MessageBoxButton.OK, MessageBoxImage.Information);
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private bool IsNameDuplicate(string name, string? currentName, bool isL1)
    {
        if (string.Equals(name, currentName, System.StringComparison.OrdinalIgnoreCase))
            return false;

        var l1Collection = (ObservableCollection<L1Rule>)L1RulesListBox.ItemsSource;
        var l2Collection = (ObservableCollection<L2Category>)L2CategoriesListBox.ItemsSource;

        return l1Collection.Any(r => string.Equals(r.Name, name, System.StringComparison.OrdinalIgnoreCase))
            || l2Collection.Any(c => string.Equals(c.Name, name, System.StringComparison.OrdinalIgnoreCase));
    }

    private void RefreshL1Collection(L1Rule selected)
    {
        var collection = (ObservableCollection<L1Rule>)L1RulesListBox.ItemsSource;
        var index = collection.IndexOf(selected);
        if (index >= 0)
        {
            collection[index] = selected;
        }
    }

    private void RefreshL2Collection(L2Category selected)
    {
        var collection = (ObservableCollection<L2Category>)L2CategoriesListBox.ItemsSource;
        var index = collection.IndexOf(selected);
        if (index >= 0)
        {
            collection[index] = selected;
        }
    }

    private void ClearL1Inputs()
    {
        L1NameTextBox.Clear();
        L1KeywordsTextBox.Clear();
        L1EffectPromptTextBox.Clear();
        L1RulesListBox.SelectedItem = null;
    }

    private void ClearL2Inputs()
    {
        L2NameTextBox.Clear();
        L2PhrasesTextBox.Clear();
        L2EffectPromptTextBox.Clear();
        L2CategoriesListBox.SelectedItem = null;
    }

    private static List<string> ParseKeywords(string text)
    {
        return text.Split(new[] { ',', '，', ';', '；', '\n', '\r' }, System.StringSplitOptions.RemoveEmptyEntries)
            .Select(k => k.Trim())
            .Where(k => !string.IsNullOrEmpty(k))
            .ToList();
    }

    private static List<string> ParsePhrases(string text)
    {
        return text.Split(new[] { '\n', '\r' }, System.StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim())
            .Where(p => !string.IsNullOrEmpty(p))
            .ToList();
    }
}
