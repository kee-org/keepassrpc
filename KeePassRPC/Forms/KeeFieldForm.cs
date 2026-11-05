using System;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
using KeePassLib;
using KeePassRPC.Models.DataExchange;
using KeePassRPC.Models.Shared;
using KeePassRPC.Properties;

namespace KeePassRPC.Forms
{
    public partial class KeeFieldForm : Form
    {
        public new string Name;
        public string Value;
        public string Id;
        public FieldType Type;
        public int Page;
        public PlaceholderHandling PlaceholderHandling;
        public string HtmlType;
        public string QuerySelector;

        public static KeeFieldForm FromField(Field field)
        {
            string id;
            string name;
            string htmlType;
            string querySelector;
            FieldMatcherConfig.GetPrimaryValues(field.MatcherConfigs, out id, out name, out htmlType, out querySelector);

            var form = new KeeFieldForm(name, field.Value, id, field.Type, field.Page,
                field.PlaceholderHandling.GetValueOrDefault(PlaceholderHandling.Default), field.ValuePath, true,
                htmlType, querySelector);

            // Read-only display of values that Kee sets automatically. Saving the form keeps them (see FieldMatcherConfig.ApplyPrimaryEdit).
            FieldMatcherConfig primary = FieldMatcherConfig.FindPrimaryCustom(field.MatcherConfigs);
            FieldMatcher primaryMatcher = primary != null ? primary.CustomMatcher : null;
            form.SetAutomaticValues(primaryMatcher != null ? primaryMatcher.Labels : null,
                primaryMatcher != null ? primaryMatcher.AutocompleteValues : null);
            return form;
        }

        private void SetAutomaticValues(string[] labels, string[] autocompleteValues)
        {
            textBoxLabels.Text = JoinForDisplay(labels);
            textBoxAutocomplete.Text = JoinForDisplay(autocompleteValues);
        }

        private static string JoinForDisplay(string[] values)
        {
            var items = values != null ? values.Where(v => !string.IsNullOrEmpty(v)).ToArray() : new string[0];
            return items.Length > 0 ? string.Join(", ", items) : "(none)";
        }

        public KeeFieldForm(string name, string value, string id, FieldType type, int page, PlaceholderHandling phh,
            string valuePath, bool editing, string htmlType, string querySelector)
        {
            InitializeComponent();
            Icon = Resources.KPRPCico;
            if (!editing)
                Text = "Add a form field";
            else
                Text = "Edit a form field";

            // The automatic labels and autocomplete values only exist for existing fields
            labelLabels.Visible = editing;
            textBoxLabels.Visible = editing;
            labelAutocomplete.Visible = editing;
            textBoxAutocomplete.Visible = editing;
            if (!editing)
            {
                // Without the automatic values section the form can be shorter.
                // Derive sizes from the laid out controls so DPI/font scaling is respected.
                int bottomMargin = ClientSize.Height - button1.Bottom;
                int gap = labelLabels.Top - groupBox1.Bottom; // 8px at 100% scaling
                int extra = gap * 5 / 2; // 20px at 100% scaling
                int buttonTop = groupBox1.Bottom + gap * 2;
                button1.Top = buttonTop;
                button2.Top = buttonTop;
                button1.Left += extra;
                button2.Left += extra;
                ClientSize = new System.Drawing.Size(ClientSize.Width + extra,
                    buttonTop + button1.Height + bottomMargin + extra);
            }

            comboBox1.Text = Utilities.FieldTypeToDisplay(type, true);
            if (valuePath == PwDefs.UserNameField)
            {
                textBox2.Text = Value = value;
                comboBox1.Enabled = false;
                label6.Visible = true;
            }
            else if (valuePath == PwDefs.PasswordField)
            {
                textBox2.Text = Value = value;
                comboBox1.Enabled = false;
                label7.Visible = true;
            }
            else
            {
                if (type == FieldType.Toggle)
                {
                    checkBox1.Visible = true;
                    Value = value;
                    checkBox1.Checked = Value == "KEEFOX_CHECKED_FLAG_TRUE" ? true : false;
                }
                else
                {
                    textBox2.Text = Value = value;
                    textBox2.Visible = true;
                    label2.Visible = true;
                }
            }

            textBox1.Text = Name = name;
            textBox3.Text = Id = id;
            Page = page;
            textBox4.Text = Page.ToString();
            textBox5.Text = QuerySelector = querySelector;
            textBox6.Text = HtmlType = htmlType;

            switch (phh)
            {
                case PlaceholderHandling.Default:
                    radioButton1.Checked = true;
                    break;
                case PlaceholderHandling.Enabled:
                    radioButton2.Checked = true;
                    break;
                case PlaceholderHandling.Disabled:
                    radioButton3.Checked = true;
                    break;
            }

            comboBox1.SelectedIndexChanged += comboBox1_SelectedIndexChanged;
        }

        private void button1_Click(object sender, EventArgs e)
        {
            if (textBox2.Visible && textBox2.Text.Length <= 0)
            {
                MessageBox.Show(this, "Please specify a value");
                DialogResult = DialogResult.None;
                return;
            }

            //TODO: Review in 2024/25 to see if we can remove this restriction after the migration to config v2
            if (textBox2.Visible && (textBox2.Text == "{USERNAME}" || textBox2.Text == "{PASSWORD}"))
            {
                MessageBox.Show(this,
                    "Please change the value of this form field - it is currently set to a value that Kee needs to reserve for internal use. Sorry, please report this on the support forums if you are inconvenienced by this choice of reserved phrase.");
                DialogResult = DialogResult.None;
                return;
            }

            Name = textBox1.Text;
            Id = textBox3.Text;
            QuerySelector = textBox5.Text;
            HtmlType = textBox6.Text;
            if (!int.TryParse(textBox4.Text, out Page)) Page = 1;
            if (comboBox1.Text == "Password")
                Type = FieldType.Password;
            else if (comboBox1.Text == "Existing")
                Type = FieldType.Existing;
            else if (comboBox1.Text == "Text")
                Type = FieldType.Text;
            else if (comboBox1.Text == "Toggle")
                Type = FieldType.Toggle;

            if (comboBox1.Text == "Toggle")
            {
                Value = checkBox1.Checked ? "KEEFOX_CHECKED_FLAG_TRUE" : "KEEFOX_CHECKED_FLAG_FALSE";
            }
            else
            {
                Value = textBox2.Text;
            }

            if (radioButton1.Checked) PlaceholderHandling = PlaceholderHandling.Default;
            if (radioButton2.Checked) PlaceholderHandling = PlaceholderHandling.Enabled;
            if (radioButton3.Checked) PlaceholderHandling = PlaceholderHandling.Disabled;
        }

        private void comboBox1_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (comboBox1.Text == "Toggle")
            {
                textBox2.Visible = false;
                label2.Visible = false;
                checkBox1.Visible = true;
                checkBox1.Checked = false;
            }
            else
            {
                textBox2.Visible = true;
                label2.Visible = true;
                checkBox1.Visible = false;
                checkBox1.Checked = false;
            }
        }

        private void linkLabel1_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            Process p = new Process();
            p = Process.Start("https://forum.kee.pm/t/placeholder-handling/1100");
        }
    }
}