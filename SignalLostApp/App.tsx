import { StatusBar } from 'expo-status-bar';
import { StyleSheet, Text, View } from 'react-native';

export default function App() {
  return (
    <View style={styles.container}>
      <Text style={styles.text}>SIGNAL LOST · TERMINAL</Text>
      <StatusBar style="light" />
    </View>
  );
}

const styles = StyleSheet.create({
  container: {
    flex: 1,
    backgroundColor: '#05080a',
    alignItems: 'center',
    justifyContent: 'center',
  },
  text: {
    color: '#3fd0d4',
    fontFamily: 'monospace',
  },
});
